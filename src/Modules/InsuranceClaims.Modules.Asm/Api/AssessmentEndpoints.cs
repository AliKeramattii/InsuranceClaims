using System.Buffers.Binary;
using System.Buffers.Text;
using System.Data.Common;
using System.Security.Cryptography;
using System.Text;
using InsuranceClaims.Modules.Asm.Persistence;
using InsuranceClaims.Modules.Case.Contracts;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace InsuranceClaims.Modules.Asm.Api;

/// <summary>
/// Assessment offers, assignments and reports. An assessor reaches a case only through an open offer
/// or an own active assignment (BR-050). Nothing here has a financial effect. Every change is
/// committed with its audit record and outbox event. Contract: wwwroot/openapi/assessments.json.
/// </summary>
internal static partial class AssessmentEndpoints
{
    internal const int ListLimit = 100;

    /// <summary>The default of BR-075; changing it needs the configuration module, not built yet.</summary>
    internal static readonly TimeSpan AcceptanceWindow = TimeSpan.FromHours(24);

    private const string Open = "Open";
    private const string Accepted = "Accepted";
    private const string Revoked = "Revoked";
    private const string Expired = "Expired";
    private const string Active = "Active";
    private const string Submitted = "Submitted";
    private const string Completed = "Completed";

    private const string OfferKind = "AssessmentOffer";
    private const string AssignmentKind = "Assignment";
    private const int ContractVersion = 1;
    private const string IdempotencyKeyHeader = "Idempotency-Key";
    private const string ReplayedHeader = "Idempotency-Replayed";

    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        RouteGroupBuilder cases = endpoints.MapGroup("/api/cases/{caseId:guid}").RequireTenantContext();
        cases.MapPost("assessment-offers", CreateOfferAsync)
            .WithName("CreateAssessmentOffer")
            .RequirePermission(TenantOperations.ManageAssessmentOffers);
        cases.MapGet("assessment", GetCaseAssessmentAsync)
            .WithName("GetCaseAssessment")
            .RequirePermission(TenantOperations.ReadAssessment);

        RouteGroupBuilder offers = endpoints.MapGroup("/api/assessment-offers").RequireTenantContext();
        offers.MapGet("mine", MyOffersAsync)
            .WithName("ListMyAssessmentOffers")
            .RequirePermission(TenantOperations.RespondToAssessmentOffers);
        offers.MapPost("{offerId:guid}/accept", AcceptAsync)
            .WithName("AcceptAssessmentOffer")
            .RequirePermission(TenantOperations.RespondToAssessmentOffers);
        offers.MapPost("{offerId:guid}/revoke", RevokeOfferAsync)
            .WithName("RevokeAssessmentOffer")
            .RequirePermission(TenantOperations.ManageAssessmentOffers);

        RouteGroupBuilder assignments = endpoints.MapGroup("/api/assignments").RequireTenantContext();
        assignments.MapGet("mine", MyAssignmentsAsync)
            .WithName("ListMyAssignments")
            .RequirePermission(TenantOperations.WorkOnAssignments);
        assignments.MapPost("{assignmentId:guid}/revoke", RevokeAssignmentAsync)
            .WithName("RevokeAssignment")
            .RequirePermission(TenantOperations.RevokeAssignments);
        MapReport(assignments.MapGroup("{assignmentId:guid}/report"));
    }

    private static async Task<IResult> CreateOfferAsync(
        Guid caseId,
        HttpContext http,
        ICaseDirectory cases,
        AsmDbContext database,
        ICurrentTenant tenant,
        IOperationLedger ledger,
        IAuditTrail audit,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        if (KeyProblem(http, out string key) is { } invalid)
        {
            return invalid;
        }

        if (await cases.FindForAssessmentAsync(caseId, cancellationToken) is not { } target)
        {
            return Unavailable();
        }

        TenantContext actor = Required(tenant);
        IdempotencyScope scope = new("AssessmentOffer.Create", ContractVersion, actor, $"case:{caseId:N}", key);
        byte[] fingerprint = Fingerprint(scope);
        if (await ledger.FindReceiptAsync(scope, cancellationToken) is { } stored)
        {
            return await ReplayOfferAsync(stored, caseId, http, database, clock, cancellationToken);
        }

        if (target.State != "Open")
        {
            return Conflict("case_not_open");
        }

        if (!target.ReviewConfirmed)
        {
            return Conflict("review_not_confirmed");
        }

        DateTimeOffset now = clock.GetUtcNow();
        List<string> assignmentStates = await database.Assignments.AsNoTracking()
            .Where(x => x.CaseId == caseId)
            .Select(x => x.State)
            .ToListAsync(cancellationToken);
        if (assignmentStates.Contains(Active))
        {
            return Conflict("assignment_active");
        }

        // A second round is a reassessment (FR-016), which is not built.
        if (assignmentStates.Contains(Submitted) || assignmentStates.Contains(Completed))
        {
            return Conflict("assessment_already_exists");
        }

        AssessmentOffer? current = await database.Offers
            .SingleOrDefaultAsync(x => x.CaseId == caseId && x.State == Open, cancellationToken);
        if (current is not null && now < current.ExpiresAt)
        {
            return Conflict("offer_already_open");
        }

        AssessmentOffer offer = new()
        {
            OwnerTenantId = actor.TenantId,
            CaseId = caseId,
            OfferId = Guid.NewGuid(),
            State = Open,
            CreatedAt = now,
            CreatedByAccountId = actor.AccountId,
            ExpiresAt = now + AcceptanceWindow,
        };

        await using (IDbContextTransaction transaction =
            await database.Database.BeginTransactionAsync(cancellationToken))
        {
            try
            {
                if (current is not null)
                {
                    current.State = Expired;
                    await database.SaveChangesAsync(cancellationToken);
                }

                database.Offers.Add(offer);
                await database.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException)
            {
                // Another request opened an offer first.
                return Conflict("offer_already_open");
            }

            DbTransaction shared = transaction.GetDbTransaction();
            await RecordAsync(
                shared, actor, "AssessmentOffer.Create", "AssessmentOffer.Created", OfferKind, offer.OfferId,
                offer.RowVersion, audit, ledger, cancellationToken);
            IdempotencyReceipt receipt = new(fingerprint, OfferKind, offer.OfferId, VersionOf(offer.RowVersion));
            if (await ledger.TryRecordReceiptAsync(shared, scope, receipt, cancellationToken))
            {
                await transaction.CommitAsync(cancellationToken);
                return Created(http, $"/api/cases/{caseId}/assessment", ToResponse(offer, now), offer.RowVersion);
            }

            await transaction.RollbackAsync(cancellationToken);
        }

        return Conflict("operation_in_progress");
    }

    private static async Task<IResult> ReplayOfferAsync(
        IdempotencyReceipt receipt,
        Guid caseId,
        HttpContext http,
        AsmDbContext database,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        AssessmentOffer? offer = await database.Offers.AsNoTracking()
            .SingleOrDefaultAsync(x => x.CaseId == caseId && x.OfferId == receipt.EffectId, cancellationToken);
        if (offer is null)
        {
            return Unavailable();
        }

        http.Response.Headers[ReplayedHeader] = "true";
        return Created(
            http, $"/api/cases/{caseId}/assessment", ToResponse(offer, clock.GetUtcNow()), offer.RowVersion);
    }

    private static async Task<IResult> MyOffersAsync(
        ICaseDirectory cases, AsmDbContext database, TimeProvider clock, CancellationToken cancellationToken)
    {
        DateTimeOffset now = clock.GetUtcNow();
        List<AssessmentOffer> offers = await database.Offers.AsNoTracking()
            .Where(x => x.State == Open && x.ExpiresAt > now)
            .OrderBy(x => x.ExpiresAt).ThenBy(x => x.OfferId)
            .Take(ListLimit)
            .ToListAsync(cancellationToken);

        List<OfferResponse> items = [];
        foreach (AssessmentOffer offer in offers)
        {
            // A case that was closed or marked as a duplicate since is no longer on offer.
            if (await cases.FindForAssessmentAsync(offer.CaseId, cancellationToken) is { State: "Open" } view)
            {
                items.Add(ToResponse(offer, now) with
                {
                    Case = new OfferCase(view.AccidentKind, view.LossKind, view.VehicleModels),
                });
            }
        }

        return Results.Ok(new OfferListResponse(items));
    }

    /// <summary>The first acceptance wins; anyone after it is told the offer is no longer open.</summary>
    private static async Task<IResult> AcceptAsync(
        Guid offerId,
        HttpContext http,
        ICaseDirectory cases,
        AsmDbContext database,
        ICurrentTenant tenant,
        IOperationLedger ledger,
        IAuditTrail audit,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        if (KeyProblem(http, out string key) is { } invalid)
        {
            return invalid;
        }

        TenantContext actor = Required(tenant);
        IdempotencyScope scope = new("AssessmentOffer.Accept", ContractVersion, actor, $"offer:{offerId:N}", key);
        byte[] fingerprint = Fingerprint(scope);
        if (await ledger.FindReceiptAsync(scope, cancellationToken) is { } stored)
        {
            // The earlier result, without giving back any authority that has ended since.
            Assignment? earlier = await database.Assignments.AsNoTracking()
                .SingleOrDefaultAsync(x => x.AssignmentId == stored.EffectId, cancellationToken);
            if (earlier is null)
            {
                return Unavailable();
            }

            http.Response.Headers[ReplayedHeader] = "true";
            return Created(
                http, "/api/assignments/mine", await ForAssessorAsync(earlier, cases, cancellationToken),
                earlier.RowVersion);
        }

        await using (IDbContextTransaction transaction =
            await database.Database.BeginTransactionAsync(cancellationToken))
        {
            // Locked, so that a second acceptance or a revocation waits for this one.
            AssessmentOffer? offer = await database.Offers
                .FromSql($"SELECT * FROM dbo.Asm_AssessmentOffer WITH (UPDLOCK) WHERE OfferId = {offerId}")
                .SingleOrDefaultAsync(cancellationToken);
            if (offer is null)
            {
                return Unavailable();
            }

            DateTimeOffset now = clock.GetUtcNow();
            if (offer.State != Open)
            {
                return Conflict(offer.State == Expired ? "offer_expired" : "offer_not_open");
            }

            if (now >= offer.ExpiresAt)
            {
                return Conflict("offer_expired");
            }

            if (await cases.FindForAssessmentAsync(offer.CaseId, cancellationToken) is not { State: "Open" })
            {
                return Conflict("case_not_open");
            }

            Assignment assignment = new()
            {
                OwnerTenantId = actor.TenantId,
                CaseId = offer.CaseId,
                AssignmentId = Guid.NewGuid(),
                OfferId = offer.OfferId,
                State = Active,
                AcceptedByAccountId = actor.AccountId,
                AcceptedAt = now,
                UpdatedAt = now,
            };
            offer.State = Accepted;
            database.Assignments.Add(assignment);
            try
            {
                await database.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException)
            {
                return Conflict("assignment_active");
            }

            DbTransaction shared = transaction.GetDbTransaction();
            await RecordAsync(
                shared, actor, "AssessmentOffer.Accept", "Assignment.Created", AssignmentKind,
                assignment.AssignmentId, assignment.RowVersion, audit, ledger, cancellationToken);
            IdempotencyReceipt receipt = new(
                fingerprint, AssignmentKind, assignment.AssignmentId, VersionOf(assignment.RowVersion));
            if (await ledger.TryRecordReceiptAsync(shared, scope, receipt, cancellationToken))
            {
                await transaction.CommitAsync(cancellationToken);
                return Created(
                    http, "/api/assignments/mine",
                    await ForAssessorAsync(assignment, cases, cancellationToken), assignment.RowVersion);
            }

            await transaction.RollbackAsync(cancellationToken);
        }

        return Conflict("operation_in_progress");
    }

    private static async Task<IResult> RevokeOfferAsync(
        Guid offerId,
        ReasonRequest body,
        HttpContext http,
        AsmDbContext database,
        ICurrentTenant tenant,
        IOperationLedger ledger,
        IAuditTrail audit,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        if (ReasonProblem(body) is { } invalid)
        {
            return invalid;
        }

        AssessmentOffer? offer = await database.Offers
            .SingleOrDefaultAsync(x => x.OfferId == offerId, cancellationToken);
        if (offer is null)
        {
            return Unavailable();
        }

        if (Precondition(http, offer.RowVersion) is { } refusal)
        {
            return refusal;
        }

        DateTimeOffset now = clock.GetUtcNow();
        if (offer.State != Open || now >= offer.ExpiresAt)
        {
            return Conflict("offer_not_open");
        }

        TenantContext actor = Required(tenant);
        offer.State = Revoked;
        offer.RevokedAt = now;
        offer.RevokedByAccountId = actor.AccountId;
        offer.RevocationReason = body.Reason!.Trim();

        await using IDbContextTransaction transaction =
            await database.Database.BeginTransactionAsync(cancellationToken);
        if (!await TrySaveAsync(database, cancellationToken))
        {
            return Stale();
        }

        await RecordAsync(
            transaction.GetDbTransaction(), actor, "AssessmentOffer.Revoke", "AssessmentOffer.Revoked", OfferKind,
            offer.OfferId, offer.RowVersion, audit, ledger, cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        SetETag(http, offer.RowVersion);
        return Results.Ok(ToResponse(offer, now));
    }

    private static async Task<IResult> MyAssignmentsAsync(
        ICaseDirectory cases, AsmDbContext database, ICurrentTenant tenant, CancellationToken cancellationToken)
    {
        Guid accountId = Required(tenant).AccountId;
        List<Assignment> assignments = await database.Assignments.AsNoTracking()
            .Where(x => x.AcceptedByAccountId == accountId)
            .OrderByDescending(x => x.AcceptedAt).ThenBy(x => x.AssignmentId)
            .Take(ListLimit)
            .ToListAsync(cancellationToken);

        List<AssignmentResponse> items = [];
        foreach (Assignment assignment in assignments)
        {
            items.Add(await ForAssessorAsync(assignment, cases, cancellationToken));
        }

        return Results.Ok(new AssignmentListResponse(items));
    }

    private static async Task<IResult> RevokeAssignmentAsync(
        Guid assignmentId,
        ReasonRequest body,
        HttpContext http,
        AsmDbContext database,
        ICurrentTenant tenant,
        IOperationLedger ledger,
        IAuditTrail audit,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        if (ReasonProblem(body) is { } invalid)
        {
            return invalid;
        }

        Assignment? assignment = await database.Assignments
            .SingleOrDefaultAsync(x => x.AssignmentId == assignmentId, cancellationToken);
        if (assignment is null)
        {
            return Unavailable();
        }

        if (Precondition(http, assignment.RowVersion) is { } refusal)
        {
            return refusal;
        }

        if (assignment.State != Active)
        {
            return Conflict("assignment_not_active");
        }

        TenantContext actor = Required(tenant);
        DateTimeOffset now = clock.GetUtcNow();
        assignment.State = Revoked;
        assignment.RevokedAt = now;
        assignment.RevokedByAccountId = actor.AccountId;
        assignment.RevocationReason = body.Reason!.Trim();
        assignment.UpdatedAt = now;

        await using IDbContextTransaction transaction =
            await database.Database.BeginTransactionAsync(cancellationToken);
        if (!await TrySaveAsync(database, cancellationToken))
        {
            return Stale();
        }

        await RecordAsync(
            transaction.GetDbTransaction(), actor, "Assignment.Revoke", "Assignment.Revoked", AssignmentKind,
            assignment.AssignmentId, assignment.RowVersion, audit, ledger, cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        SetETag(http, assignment.RowVersion);
        return Results.Ok(ToResponse(assignment));
    }

    private static async Task<IResult> GetCaseAssessmentAsync(
        Guid caseId,
        ICaseDirectory cases,
        AsmDbContext database,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        if (await cases.FindAsync(caseId, cancellationToken) is null)
        {
            return Unavailable();
        }

        DateTimeOffset now = clock.GetUtcNow();
        List<AssessmentOffer> offers = await database.Offers.AsNoTracking()
            .Where(x => x.CaseId == caseId)
            .OrderByDescending(x => x.CreatedAt).ThenBy(x => x.OfferId)
            .Take(ListLimit)
            .ToListAsync(cancellationToken);
        List<Assignment> assignments = await database.Assignments.AsNoTracking()
            .Where(x => x.CaseId == caseId)
            .OrderByDescending(x => x.AcceptedAt).ThenBy(x => x.AssignmentId)
            .Take(ListLimit)
            .ToListAsync(cancellationToken);

        List<ReportResponse> reports = [];
        foreach (Assignment assignment in assignments)
        {
            reports.Add(new ReportResponse(
                ToResponse(assignment),
                await VersionsAsync(database, assignment.AssignmentId, cancellationToken)));
        }

        return Results.Ok(new CaseAssessmentResponse([.. offers.Select(x => ToResponse(x, now))], reports));
    }

    /// <summary>The case is shown to the assessor only while the assignment is active (BR-050).</summary>
    private static async Task<AssignmentResponse> ForAssessorAsync(
        Assignment assignment, ICaseDirectory cases, CancellationToken cancellationToken)
    {
        if (assignment.State != Active
            || await cases.FindForAssessmentAsync(assignment.CaseId, cancellationToken) is not { } view)
        {
            return ToResponse(assignment);
        }

        return ToResponse(assignment) with
        {
            Case = new AssignmentCase(
                view.AccidentKind, view.LossKind, view.VehicleModels, view.AccidentOccurredAt, view.Address),
        };
    }

    private static OfferResponse ToResponse(AssessmentOffer offer, DateTimeOffset now) => new(
        offer.OfferId,
        offer.CaseId,
        offer.State == Open && now >= offer.ExpiresAt ? Expired : offer.State,
        offer.CreatedAt,
        offer.ExpiresAt,
        VersionOf(offer.RowVersion));

    private static AssignmentResponse ToResponse(Assignment assignment) => new(
        assignment.AssignmentId,
        assignment.CaseId,
        assignment.OfferId,
        assignment.State,
        assignment.AcceptedAt,
        assignment.AcceptedByAccountId,
        assignment.RevokedAt,
        assignment.RevocationReason,
        VersionOf(assignment.RowVersion));

    private static ApiProblem? KeyProblem(HttpContext http, out string key)
    {
        key = string.Empty;
        if (http.Request.Headers[IdempotencyKeyHeader] is not [{ } value])
        {
            return new ApiProblem(StatusCodes.Status400BadRequest, "idempotency_key_required");
        }

        key = value;
        return value.Length is >= 8 and <= 128 && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_')
            ? null
            : ApiProblem.InvalidFields(new Dictionary<string, string[]>
            {
                [IdempotencyKeyHeader] = ["Must be 8 to 128 ASCII letters, digits, hyphens or underscores."],
            });
    }

    /// <summary>These operations have no body; the scope is the whole request.</summary>
    private static byte[] Fingerprint(IdempotencyScope scope) =>
        SHA256.HashData(Encoding.UTF8.GetBytes(scope.OperationCode + "|" + scope.ResourceScope));

    internal static bool IsText(string? value, int maximum) =>
        !string.IsNullOrWhiteSpace(value) && value.Trim().Length <= maximum
        && !value.Any(c => char.IsControl(c) && c is not ('\r' or '\n'));

    private static ApiProblem? ReasonProblem(ReasonRequest body) => IsText(body.Reason, 500)
        ? null
        : ApiProblem.InvalidFields(
            new Dictionary<string, string[]> { ["reason"] = ["Required, 1 to 500 characters."] });

    /// <summary>428 or 412; null when the caller holds the current version.</summary>
    private static ApiProblem? Precondition(HttpContext http, byte[] rowVersion)
    {
        var ifMatch = http.Request.Headers.IfMatch;
        if (ifMatch.Count == 0)
        {
            return new ApiProblem(StatusCodes.Status428PreconditionRequired);
        }

        return ifMatch.Count == 1
            && string.Equals(ifMatch[0], $"\"{VersionOf(rowVersion)}\"", StringComparison.Ordinal)
                ? null
                : Stale();
    }

    private static async Task<bool> TrySaveAsync(AsmDbContext database, CancellationToken cancellationToken)
    {
        try
        {
            await database.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            return false;
        }
    }

    private static async Task RecordAsync(
        DbTransaction transaction,
        TenantContext actor,
        string action,
        string eventType,
        string resourceKind,
        Guid resourceId,
        byte[] rowVersion,
        IAuditTrail audit,
        IOperationLedger ledger,
        CancellationToken cancellationToken)
    {
        await audit.AppendAsync(
            transaction,
            new AuditEffect(
                action, actor.AccountId, actor.TenantId, actor.OrganizationId, resourceKind, resourceId)
            {
                ResourceVersion = VersionOf(rowVersion),
            },
            cancellationToken);
        await ledger.EnqueueAsync(
            transaction,
            new OutboxMessage(
                actor.TenantId, resourceKind, resourceId, BinaryPrimitives.ReadInt64BigEndian(rowVersion), eventType),
            cancellationToken);
    }

    private static TenantContext Required(ICurrentTenant tenant) =>
        tenant.Context ?? throw new InvalidOperationException("The endpoint ran without a tenant context.");

    private static string VersionOf(byte[] rowVersion) => Base64Url.EncodeToString(rowVersion);

    private static void SetETag(HttpContext http, byte[] rowVersion) =>
        http.Response.Headers.ETag = $"\"{VersionOf(rowVersion)}\"";

    private static IResult Created<T>(HttpContext http, string location, T body, byte[] rowVersion)
    {
        SetETag(http, rowVersion);
        return Results.Created(location, body);
    }

    private static ApiProblem Unavailable() => new(StatusCodes.Status404NotFound);

    private static ApiProblem Conflict(string code) => new(StatusCodes.Status409Conflict, code);

    private static ApiProblem Stale() => new(StatusCodes.Status412PreconditionFailed);
}
