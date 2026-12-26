using System.Buffers.Binary;
using System.Buffers.Text;
using System.Data.Common;
using System.Security.Cryptography;
using System.Text;
using InsuranceClaims.Modules.Asm.Persistence;
using InsuranceClaims.Modules.Case.Contracts;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.AspNetCore.Authorization;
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
        MapBodily(cases);
        cases.MapPost("assessment-offers", CreateOfferAsync)
            .WithName("CreateAssessmentOffer")
            .RequirePermission(TenantOperations.ManageAssessmentOffers);
        cases.MapPost("financial-reassessment-offers", CreateFinancialReassessmentAsync)
            .WithName("CreateFinancialReassessmentOffer")
            .RequirePermission(TenantOperations.OfferReassessment);
        cases.MapPost("financial-reassessment-assignments", AssignFinancialReassessmentAsync)
            .WithName("AssignFinancialReassessment")
            .RequirePermission(TenantOperations.AssignReassessment);
        cases.MapGet("assessment", GetCaseAssessmentAsync)
            .WithName("GetCaseAssessment")
            .RequirePermission(TenantOperations.ReadAssessment);
        cases.MapGet("assessment/status", GetAssessmentStatusAsync)
            .WithName("GetCaseAssessmentStatus")
            .RequirePermission(TenantOperations.ReadAssessment);
        cases.MapGet("assessment/assignments/{assignmentId:guid}/progress-history", ListProgressHistoryAsync)
            .WithName("GetAssessmentProgressHistory")
            .RequirePermission(TenantOperations.ReadAssessment);
        cases.MapPost("assessment-rounds/{offerId:guid}/resolve", ResolveRoundAsync)
            .WithName("ResolveAssessmentRound")
            .RequirePermission(TenantOperations.ResolveAssessmentRounds);

        RouteGroupBuilder offers = endpoints.MapGroup("/api/assessment-offers").RequireTenantContext();
        offers.MapGet("mine", MyOffersAsync)
            .WithName("ListMyAssessmentOffers")
            .RequirePermission(TenantOperations.RespondToAssessmentOffers);
        offers.MapPost("{offerId:guid}/decline", DeclineAsync)
            .WithName("DeclineAssessmentOffer")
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
        assignments.MapPut("{assignmentId:guid}/progress", UpdateProgressAsync)
            .WithName("UpdateAssignmentProgress")
            .RequirePermission(TenantOperations.WorkOnAssignments);
        assignments.MapPost("{assignmentId:guid}/revoke", RevokeAssignmentAsync)
            .WithName("RevokeAssignment")
            .RequirePermission(TenantOperations.RevokeAssignments);
        MapReport(assignments.MapGroup("{assignmentId:guid}/report"));
    }

    private static Task<IResult> CreateOfferAsync(
        Guid caseId, HttpContext http, ICaseDirectory cases, AsmDbContext database, ICurrentTenant tenant,
        IOperationLedger ledger, IAuditTrail audit, IAssessorEligibility eligibility, TimeProvider clock,
        CancellationToken cancellationToken) =>
        AllocateAsync(caseId, null, null, http, cases, database, tenant, ledger, audit, eligibility, clock,
            cancellationToken);

    private static Task<IResult> CreateFinancialReassessmentAsync(
        Guid caseId, FinancialReassessmentRequest body, HttpContext http, ICaseDirectory cases, AsmDbContext database,
        ICurrentTenant tenant, IOperationLedger ledger, IAuditTrail audit, IAssessorEligibility eligibility,
        TimeProvider clock, CancellationToken cancellationToken) =>
        ReassessAsync(caseId, body, null, http, cases, database, tenant, ledger, audit, eligibility, clock,
            cancellationToken);

    private static Task<IResult> AssignFinancialReassessmentAsync(
        Guid caseId, DirectFinancialReassessmentRequest body, HttpContext http, ICaseDirectory cases,
        AsmDbContext database, ICurrentTenant tenant, IOperationLedger ledger, IAuditTrail audit,
        IAssessorEligibility eligibility, TimeProvider clock, CancellationToken cancellationToken) =>
        body.AssessorAccountId is { } assessorAccountId && assessorAccountId != Guid.Empty
            ? ReassessAsync(caseId, new(body.PreviousAssignmentId, body.PreviousReportVersion, body.Reason),
                assessorAccountId, http, cases, database, tenant, ledger, audit, eligibility, clock, cancellationToken)
            : Task.FromResult<IResult>(ApiProblem.InvalidFields(new Dictionary<string, string[]>
            {
                ["assessorAccountId"] = ["An assessor account is required."],
            }));

    private static async Task<IResult> ReassessAsync(
        Guid caseId, FinancialReassessmentRequest body, Guid? assessorAccountId, HttpContext http,
        ICaseDirectory cases, AsmDbContext database, ICurrentTenant tenant, IOperationLedger ledger,
        IAuditTrail audit, IAssessorEligibility eligibility, TimeProvider clock,
        CancellationToken cancellationToken)
    {
        if (body.PreviousAssignmentId is not { } assignmentId || assignmentId == Guid.Empty
            || body.PreviousReportVersion is not > 0)
        {
            return ApiProblem.InvalidFields(new Dictionary<string, string[]>
            {
                ["previousReport"] = ["An assignment and a positive report version are required."],
            });
        }

        if (ReasonProblem(new ReasonRequest(body.Reason)) is { } invalid)
        {
            return invalid;
        }

        return await AllocateAsync(caseId,
            new ReassessmentReference(assignmentId, body.PreviousReportVersion.Value, body.Reason!.Trim()),
            assessorAccountId, http, cases, database, tenant, ledger, audit, eligibility, clock, cancellationToken);
    }

    private static async Task<IResult> AllocateAsync(
        Guid caseId,
        ReassessmentReference? previousReport,
        Guid? assessorAccountId,
        HttpContext http,
        ICaseDirectory cases,
        AsmDbContext database,
        ICurrentTenant tenant,
        IOperationLedger ledger,
        IAuditTrail audit,
        IAssessorEligibility eligibility,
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
        bool direct = assessorAccountId.HasValue;
        string action = direct ? TenantOperations.AssignReassessment.Code
            : previousReport is null ? "AssessmentOffer.Create" : TenantOperations.OfferReassessment.Code;
        IdempotencyScope scope = new(action, ContractVersion, actor, $"case:{caseId:N}", key);
        byte[] fingerprint = direct
            ? SHA256.HashData(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new { previousReport, assessorAccountId }))
            : previousReport is null ? Fingerprint(scope)
            : SHA256.HashData(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(previousReport));
        if (await ledger.FindReceiptAsync(scope, cancellationToken) is { } stored)
        {
            return await ReplayAllocationAsync(stored, fingerprint, caseId, http, database, clock, cancellationToken);
        }

        if (target.State != "Open")
        {
            return Conflict("case_not_open");
        }

        if (!target.ReviewConfirmed)
        {
            return Conflict("review_not_confirmed");
        }

        if (previousReport is not null && target.LossKind is not ("Financial" or "Both"))
        {
            return Conflict("financial_reassessment_unavailable");
        }

        await using IDbContextTransaction transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        DbTransaction shared = transaction.GetDbTransaction();
        // Creation and acceptance take the case lock first to serialize against each other and case decisions.
        if (await cases.LockAsync(caseId, shared, cancellationToken) is not { State: Open } parent)
        {
            return Conflict("case_not_open");
        }
        if (parent.LossKind is not ("Financial" or "Both"))
        {
            return Conflict("bodily_assessment_unavailable");
        }

        if (await AssessmentClosureCheck.UnresolvedBodilyAsync(database, caseId, cancellationToken))
            return Conflict("assessment_round_unresolved");

        // Revocation and expiry also update the offer row itself.
        AssessmentOffer? current = await database.Offers
            .FromSql($"""
                SELECT * FROM dbo.Asm_AssessmentOffer WITH (UPDLOCK)
                WHERE OwnerTenantId = {actor.TenantId} AND CaseId = {caseId} AND State = 'Open'
                """)
            .SingleOrDefaultAsync(cancellationToken);
        if (await ledger.FindReceiptAsync(scope, cancellationToken) is { } concurrentReceipt)
        {
            return await ReplayAllocationAsync(concurrentReceipt, fingerprint, caseId, http, database, clock, cancellationToken);
        }

        DateTimeOffset now = clock.GetUtcNow();
        if (current is not null && now < current.ExpiresAt)
        {
            return Conflict("offer_already_open");
        }

        var caseAssignments = database.Assignments.AsNoTracking().Where(x => x.CaseId == caseId);
        if (await caseAssignments.AnyAsync(x => x.State == Active, cancellationToken))
        {
            return Conflict("assignment_active");
        }

        if (await caseAssignments.AnyAsync(x => x.State == Submitted || (previousReport == null && x.State == Completed),
                cancellationToken))
        {
            return Conflict("assessment_already_exists");
        }

        if (previousReport is not null)
        {
            ReportVersion? report = await database.ReportVersions.AsNoTracking().SingleOrDefaultAsync(x =>
                x.CaseId == caseId && x.AssignmentId == previousReport.AssignmentId
                && x.VersionNumber == previousReport.VersionNumber && x.State == "Approved", cancellationToken);
            if (report is null)
            {
                return Conflict("approved_report_required");
            }

            if (direct && report.SubmittedByAccountId == assessorAccountId)
            {
                return Conflict("different_assessor_required");
            }
        }

        if (!await eligibility.HasEligibleAssessorAsync(actor.TenantId, assessorAccountId, shared, cancellationToken))
        {
            return Conflict(direct ? "assessor_ineligible" : "no_eligible_assessor");
        }

        AssessmentOffer offer = new()
        {
            OwnerTenantId = actor.TenantId,
            CaseId = caseId,
            OfferId = Guid.NewGuid(),
            State = direct ? Accepted : Open,
            CreatedAt = now,
            CreatedByAccountId = actor.AccountId,
            ExpiresAt = direct ? now : now + AcceptanceWindow,
            PreviousAssignmentId = previousReport?.AssignmentId,
            PreviousReportVersion = previousReport?.VersionNumber,
            ReassessmentReason = previousReport?.Reason,
            IsDirectAssignment = direct,
        };

        if (current is not null)
        {
            current.State = Expired;
            await database.SaveChangesAsync(cancellationToken);
        }
        database.Offers.Add(offer);
        Assignment? assignment = null;
        if (assessorAccountId is { } assignee)
        {
            assignment = NewAssignment(offer, assignee, now);
            database.Assignments.Add(assignment);
        }
        await database.SaveChangesAsync(cancellationToken);

        string kind = direct ? AssignmentKind : OfferKind;
        Guid effectId = assignment?.AssignmentId ?? offer.OfferId;
        byte[] rowVersion = assignment?.RowVersion ?? offer.RowVersion;
        await RecordAsync(shared, actor, action, direct ? "Assignment.Created" : "AssessmentOffer.Created", kind,
            effectId, rowVersion, audit, ledger, cancellationToken);
        IdempotencyReceipt receipt = new(fingerprint, kind, effectId, VersionOf(rowVersion));
        if (!await ledger.TryRecordReceiptAsync(shared, scope, receipt, cancellationToken))
        {
            return Conflict("operation_in_progress");
        }

        await transaction.CommitAsync(cancellationToken);
        string location = $"/api/cases/{caseId}/assessment";
        return assignment is null
            ? Created(http, location, ToResponse(offer, now, includePreviousReport: true), rowVersion)
            : Created(http, location, ToResponse(assignment) with { ReassessmentScope = "Financial" }, rowVersion);
    }

    private static async Task<IResult> ReplayAllocationAsync(
        IdempotencyReceipt receipt,
        byte[] fingerprint,
        Guid caseId,
        HttpContext http,
        AsmDbContext database,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        if (!CryptographicOperations.FixedTimeEquals(receipt.Fingerprint, fingerprint))
        {
            return Conflict("idempotency_conflict");
        }

        string location = $"/api/cases/{caseId}/assessment";
        if (receipt.EffectKind == AssignmentKind)
        {
            Assignment? assignment = await database.Assignments.AsNoTracking()
                .SingleOrDefaultAsync(x => x.CaseId == caseId && x.AssignmentId == receipt.EffectId, cancellationToken);
            if (assignment is null)
            {
                return Unavailable();
            }

            http.Response.Headers[ReplayedHeader] = "true";
            return Created(http, location, ToResponse(assignment) with { ReassessmentScope = "Financial" },
                assignment.RowVersion);
        }

        AssessmentOffer? offer = await database.Offers.AsNoTracking()
            .SingleOrDefaultAsync(x => x.CaseId == caseId && x.OfferId == receipt.EffectId, cancellationToken);
        if (offer is null)
        {
            return Unavailable();
        }

        http.Response.Headers[ReplayedHeader] = "true";
        return Created(
            http, location, ToResponse(offer, clock.GetUtcNow(), includePreviousReport: true), offer.RowVersion);
    }

    private static async Task<IResult> MyOffersAsync(
        ICaseDirectory cases, AsmDbContext database, ICurrentTenant tenant, TimeProvider clock, CancellationToken cancellationToken)
    {
        DateTimeOffset now = clock.GetUtcNow();
        Guid account = Required(tenant).AccountId;
        List<AssessmentOffer> offers = await database.Offers.AsNoTracking()
            .Where(x => !database.Declines.Any(d => d.CaseId == x.CaseId && d.OfferId == x.OfferId && d.AccountId == account))
            .Where(x => x.State == Open && x.ExpiresAt > now)
            .OrderBy(x => x.ExpiresAt).ThenBy(x => x.OfferId)
            .Take(ListLimit)
            .ToListAsync(cancellationToken);

        List<OfferResponse> items = [];
        foreach (AssessmentOffer offer in offers)
        {
            // A case that was closed or marked as a duplicate since is no longer on offer.
            if (await cases.FindForAssessmentAsync(offer.CaseId, cancellationToken) is { State: "Open", LossKind: "Financial" or "Both" } view)
            {
                items.Add(ToResponse(offer, now) with
                {
                    Case = new OfferCase(view.AccidentKind, view.LossKind, view.VehicleModels),
                });
            }
        }

        return Results.Ok(new OfferListResponse(items));
    }

    // A decline belongs only to the responding account. Serialize it with acceptance and revocation.
    private static async Task<IResult> DeclineAsync(Guid offerId, HttpContext http, ICaseDirectory cases,
        AsmDbContext database, ICurrentTenant tenant, IOperationLedger ledger, IAuditTrail audit,
        IAssessorEligibility eligibility, TimeProvider clock, CancellationToken token)
    {
        if (KeyProblem(http, out string key) is { } invalid) return invalid;
        var actor = Required(tenant);
        var scope = new IdempotencyScope("AssessmentOffer.Decline", ContractVersion, actor, $"offer:{offerId:N}", key);
        await using var transaction = await database.Database.BeginTransactionAsync(token);
        var shared = transaction.GetDbTransaction();
        var caseId = await database.Offers.Where(x => x.OfferId == offerId).Select(x => (Guid?)x.CaseId).SingleOrDefaultAsync(token);
        if (caseId is null) return Unavailable();
        var parent = await cases.LockAsync(caseId.Value, shared, token);
        var offer = await database.Offers.FromSql($"""
            SELECT * FROM dbo.Asm_AssessmentOffer WITH (UPDLOCK)
            WHERE OwnerTenantId = {actor.TenantId} AND CaseId = {caseId.Value} AND OfferId = {offerId}
            """).SingleOrDefaultAsync(token);
        if (offer is null || parent is null) return Unavailable();
        if (!await eligibility.HasEligibleAssessorAsync(actor.TenantId, actor.AccountId, shared, token))
            return Conflict("assessor_ineligible");
        if (http.Request.Headers.IfMatch.Count == 0) return new ApiProblem(StatusCodes.Status428PreconditionRequired);
        byte[] fingerprint = SHA256.HashData(Encoding.UTF8.GetBytes(http.Request.Headers.IfMatch.ToString()));
        var result = new { offerId, declined = true };
        if (await ledger.FindReceiptAsync(scope, token) is { } receipt)
        {
            if (!CryptographicOperations.FixedTimeEquals(receipt.Fingerprint, fingerprint))
                return Conflict("idempotency_conflict");
            http.Response.Headers[ReplayedHeader] = "true";
            return Results.Ok(result);
        }
        if (Precondition(http, offer.RowVersion) is { } stale) return stale;
        var now = clock.GetUtcNow();
        if (parent.State != Open || parent.LossKind is not ("Financial" or "Both") || offer.State != Open
            || await database.Declines.AnyAsync(x => x.CaseId == caseId && x.OfferId == offerId && x.AccountId == actor.AccountId, token))
            return Conflict("offer_not_open");
        if (offer.ExpiresAt <= now) return Conflict("offer_expired");

        var decline = new OfferDecline
        {
            OwnerTenantId = actor.TenantId, CaseId = caseId.Value, OfferId = offerId,
            AccountId = actor.AccountId, DeclinedAt = now,
        };
        database.Declines.Add(decline);
        await database.SaveChangesAsync(token);
        await RecordAsync(shared, actor, scope.OperationCode, "AssessmentOffer.Declined", OfferKind,
            offerId, decline.RowVersion, audit, ledger, token);
        if (!await ledger.TryRecordReceiptAsync(shared, scope, new(fingerprint, OfferKind, offerId,
            VersionOf(decline.RowVersion)), token)) return Conflict("operation_in_progress");
        await transaction.CommitAsync(token);
        return Results.Ok(result);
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
        IAssessorEligibility eligibility,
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
            return await ReplayAsync(stored);
        }

        await using (IDbContextTransaction transaction =
            await database.Database.BeginTransactionAsync(cancellationToken))
        {
            Guid? caseId = await database.Offers.AsNoTracking().Where(x => x.OfferId == offerId)
                .Select(x => (Guid?)x.CaseId).SingleOrDefaultAsync(cancellationToken);
            if (caseId is null)
            {
                return Unavailable();
            }

            DbTransaction shared = transaction.GetDbTransaction();
            CaseStatus? parent = await cases.LockAsync(caseId.Value, shared, cancellationToken);

            // Locked, so that a second acceptance or a revocation waits for this one.
            AssessmentOffer? offer = await database.Offers
                .FromSql($"""
                    SELECT * FROM dbo.Asm_AssessmentOffer WITH (UPDLOCK)
                    WHERE OwnerTenantId = {actor.TenantId} AND CaseId = {caseId.Value} AND OfferId = {offerId}
                    """)
                .SingleOrDefaultAsync(cancellationToken);
            if (offer is null)
            {
                return Unavailable();
            }

            if (await ledger.FindReceiptAsync(scope, cancellationToken) is { } concurrentReceipt)
            {
                return await ReplayAsync(concurrentReceipt);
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

            if (parent is not { State: Open })
            {
                return Conflict("case_not_open");
            }
            if (parent.LossKind is not ("Financial" or "Both"))
            {
                return Conflict("bodily_assessment_unavailable");
            }

            if (!await eligibility.HasEligibleAssessorAsync(actor.TenantId, actor.AccountId, shared, cancellationToken))
            {
                return Conflict("assessor_ineligible");
            }

            if (await database.Declines.AnyAsync(d => d.CaseId == caseId && d.OfferId == offerId
                && d.AccountId == actor.AccountId, cancellationToken))
            {
                return Conflict("offer_not_open");
            }
            Assignment assignment = NewAssignment(offer, actor.AccountId, now);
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
                    await ForAssessorAsync(assignment, cases, database, cancellationToken), assignment.RowVersion);
            }

            await transaction.RollbackAsync(cancellationToken);
        }

        return Conflict("operation_in_progress");

        async Task<IResult> ReplayAsync(IdempotencyReceipt receipt)
        {
            // Return the previous effect with its current scope, including any loss of case access.
            Assignment? earlier = await database.Assignments.AsNoTracking()
                .SingleOrDefaultAsync(x => x.AssignmentId == receipt.EffectId, cancellationToken);
            if (earlier is null)
            {
                return Unavailable();
            }

            http.Response.Headers[ReplayedHeader] = "true";
            return Created(http, "/api/assignments/mine",
                await ForAssessorAsync(earlier, cases, database, cancellationToken), earlier.RowVersion);
        }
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
        string? state, int? offset, int? limit, HttpContext http, ICaseDirectory cases,
        AsmDbContext database, ICurrentTenant tenant, CancellationToken cancellationToken)
    {
        int skip = offset ?? 0;
        int count = limit ?? ListLimit;
        Dictionary<string, string[]> errors = [];
        if (state is not (null or Active or Submitted or Completed or Revoked))
        {
            errors["state"] = ["Must be Active, Submitted, Completed or Revoked."];
        }
        if (count is < 1 or > ListLimit || skip < 0 || skip > int.MaxValue - count)
        {
            errors["page"] = ["Invalid offset or limit."];
        }
        if (errors.Count != 0)
        {
            return ApiProblem.InvalidFields(errors);
        }

        Guid accountId = Required(tenant).AccountId;
        List<Assignment> assignments = await database.Assignments.AsNoTracking()
            .Where(x => x.AcceptedByAccountId == accountId && (state == null || x.State == state))
            .OrderByDescending(x => x.AcceptedAt).ThenBy(x => x.AssignmentId)
            .Skip(skip).Take(count + 1)
            .ToListAsync(cancellationToken);

        List<AssignmentResponse> items = [];
        foreach (Assignment assignment in assignments.Take(count))
        {
            items.Add(await ForAssessorAsync(assignment, cases, database, cancellationToken));
        }

        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new AssignmentListResponse(items, assignments.Count > count ? skip + count : null));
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
        HttpContext http,
        ICaseDirectory cases,
        AsmDbContext database,
        ICurrentTenant tenant,
        IDisclosureAudit audit,
        IAuthorizationService authorization,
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
                await VersionsAsync(database, assignment.AssignmentId, cancellationToken, includeActors: true)));
        }

        if (reports.Any(report => report.Versions.Count > 0))
        {
            TenantContext actor = Required(tenant);
            await audit.RecordDisclosureAsync(new AuditEffect("Assessment.ReadReportHistory", actor.AccountId,
                actor.TenantId, actor.OrganizationId, "Case", caseId) { AuditKind = "SensitiveAccess" }, cancellationToken);
        }
        http.Response.Headers.CacheControl = "no-store";
        async Task<bool> AllowsAsync(TenantOperation operation) =>
            (await authorization.AuthorizeAsync(http.User, http, new TenantPermissionRequirement(operation))).Succeeded;

        CaseAssessmentPermissions permissions = new(
            await AllowsAsync(TenantOperations.ManageAssessmentOffers),
            await AllowsAsync(TenantOperations.OfferReassessment),
            await AllowsAsync(TenantOperations.AssignReassessment),
            await AllowsAsync(TenantOperations.RevokeAssignments),
            await AllowsAsync(TenantOperations.ResolveAssessmentRounds),
            await AllowsAsync(TenantOperations.ReviewReports));
        return Results.Ok(new CaseAssessmentResponse(
            [.. offers.Select(x => ToResponse(x, now, includePreviousReport: true))], reports, permissions));
    }

    /// <summary>The case is shown to the assessor only while the assignment is active (BR-050).</summary>
    private static async Task<AssignmentResponse> ForAssessorAsync(
        Assignment assignment, ICaseDirectory cases, AsmDbContext database, CancellationToken cancellationToken)
    {
        if (assignment.State != Active
            || await cases.FindForAssessmentAsync(assignment.CaseId, cancellationToken) is not { State: Open, LossKind: "Financial" or "Both" } view)
        {
            return ToResponse(assignment);
        }

        bool isReassessment = await database.Offers.AnyAsync(x => x.CaseId == assignment.CaseId
            && x.OfferId == assignment.OfferId && x.PreviousAssignmentId != null, cancellationToken);

        return ToResponse(assignment) with
        {
            ReassessmentScope = isReassessment ? "Financial" : null,
            Case = new AssignmentCase(
                view.AccidentKind, view.LossKind, view.VehicleModels, view.AccidentOccurredAt, view.Address),
        };
    }

    private static OfferResponse ToResponse(AssessmentOffer offer, DateTimeOffset now, bool includePreviousReport = false) => new(
        offer.OfferId,
        offer.CaseId,
        offer.State == Open && now >= offer.ExpiresAt ? Expired : offer.State,
        offer.CreatedAt,
        offer.ExpiresAt,
        VersionOf(offer.RowVersion),
        ReassessmentScope: offer.PreviousAssignmentId is null ? null : "Financial",
        PreviousReport: includePreviousReport && offer.PreviousAssignmentId is { } previousId
            ? new ReassessmentReference(previousId, offer.PreviousReportVersion!.Value, offer.ReassessmentReason!) : null,
        IsDirectAssignment: offer.IsDirectAssignment,
        Resolution: includePreviousReport && offer.ResolutionOutcome is not null ? ResolutionOf(offer) : null);

    private static Assignment NewAssignment(AssessmentOffer offer, Guid accountId, DateTimeOffset now) => new()
    {
        OwnerTenantId = offer.OwnerTenantId,
        CaseId = offer.CaseId,
        AssignmentId = Guid.NewGuid(),
        OfferId = offer.OfferId,
        State = Active,
        AcceptedByAccountId = accountId,
        AcceptedAt = now,
        UpdatedAt = now,
    };

    private static AssignmentResponse ToResponse(Assignment assignment) => new(
        assignment.AssignmentId,
        assignment.CaseId,
        assignment.OfferId,
        assignment.State,
        assignment.AcceptedAt,
        assignment.AcceptedByAccountId,
        assignment.RevokedAt,
        assignment.RevocationReason,
        VersionOf(assignment.RowVersion),
        ProgressState: assignment.ProgressState);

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
