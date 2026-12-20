using System.Buffers.Binary;
using System.Buffers.Text;
using System.Data.Common;
using System.Security.Cryptography;
using System.Text.Json.Serialization;
using InsuranceClaims.Modules.Asm.Contracts;
using InsuranceClaims.Modules.Case.Contracts;
using InsuranceClaims.Modules.Clm.Contracts;
using InsuranceClaims.Modules.Clm.Persistence;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace InsuranceClaims.Modules.Clm.Api;

internal static partial class ClaimDraftEndpoints
{
    private const int InitialVersion = 1;
    private const int ListLimit = 100;
    private const string Draft = "Draft";
    private const string ResourceKind = "ClaimRequest";
    private const string CreateAction = "ClaimDraft.Create";
    private const string UpdateAction = "ClaimDraft.Update";
    private const string DraftCreated = "ClaimDraftCreated";
    private const string DraftUpdated = "ClaimDraftUpdated";
    private const string Cancelled = "Cancelled";
    private const string DraftCancelled = "ClaimCancelled";

    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        RouteGroupBuilder claims = endpoints.MapGroup("/api/cases/{caseId:guid}/claims").RequireTenantContext();
        claims.MapGet("", ListAsync).WithName("ListClaimDrafts").RequirePermission(TenantOperations.ReadClaimDrafts);
        claims.MapPost("", CreateAsync).WithName("CreateClaimDraft").RequirePermission(TenantOperations.ManageClaimDrafts);
        claims.MapGet("{requestId:guid}", GetAsync).WithName("GetClaimDraft").RequirePermission(TenantOperations.ReadClaimDrafts);
        claims.MapPut("{requestId:guid}", UpdateAsync).WithName("UpdateClaimDraft").RequirePermission(TenantOperations.ManageClaimDrafts);
        claims.MapGet("{requestId:guid}/history", HistoryAsync).WithName("GetClaimHistory")
            .RequirePermission(TenantOperations.ReadClaimDrafts);
        claims.MapPost("{requestId:guid}/cancel", CancelAsync).WithName("CancelClaimDraft")
            .RequirePermission(TenantOperations.CancelClaimDrafts);
        claims.MapGet("{requestId:guid}/referral-destination", GetReferralDestinationAsync)
            .WithName("GetClaimReferralDestination").RequirePermission(TenantOperations.ReadClaimDrafts);
        claims.MapGet("{requestId:guid}/submission-readiness", GetSubmissionReadinessAsync)
            .WithName("GetClaimSubmissionReadiness").RequirePermission(TenantOperations.ReadClaimDrafts);
        claims.MapPost("{requestId:guid}/submit", SubmitClaimAsync)
            .WithName("SubmitClaimRequest").RequirePermission(TenantOperations.SubmitClaimRequests);
        claims.MapPost("{requestId:guid}/revise", ReviseClaimAsync)
            .WithName("ReviseClaimRequest").RequirePermission(TenantOperations.ReviseClaimRequests);
        claims.MapPost("{requestId:guid}/replacement", CreateReplacementAsync)
            .WithName("CreateClaimReplacement").RequirePermission(TenantOperations.ReadClaimDrafts)
            .RequirePermission(TenantOperations.CreateClaimReplacements);
        claims.MapGet("{requestId:guid}/responses/{version:int}", GetClaimResponseAsync)
            .WithName("GetClaimResponse").RequirePermission(TenantOperations.ReadClaimDrafts);
        claims.MapGet("{requestId:guid}/disposition", GetDispositionAsync)
            .WithName("GetClaimDisposition").RequirePermission(TenantOperations.ReadClaimFinancials);
        claims.MapPost("{requestId:guid}/disposition", RecordDispositionAsync)
            .WithName("RecordClaimDisposition").RequirePermission(TenantOperations.ReadClaimFinancials)
            .RequirePermission(TenantOperations.RecordClaimDisposition);
        claims.MapGet("{requestId:guid}/responses/{version:int}/objections", ListObjectionsAsync)
            .WithName("ListClaimObjections").RequirePermission(TenantOperations.ReadClaimDrafts);
        claims.MapPost("{requestId:guid}/responses/{version:int}/objections", RegisterObjectionAsync)
            .WithName("RegisterClaimObjection").RequirePermission(TenantOperations.ReadClaimDrafts)
            .RequirePermission(TenantOperations.RegisterClaimObjections);
        claims.MapGet("{requestId:guid}/responses/{version:int}/objections/{objectionId:guid}/reviews", GetObjectionHistoryAsync)
            .WithName("GetClaimObjectionReviewHistory").RequirePermission(TenantOperations.ReadClaimDrafts);
        claims.MapPost("{requestId:guid}/responses/{version:int}/objections/{objectionId:guid}/reviews", ReviewObjectionAsync)
            .WithName("ReviewClaimObjection").RequirePermission(TenantOperations.ReadClaimDrafts)
            .RequirePermission(TenantOperations.ReviewClaimObjections);
        claims.MapGet("{requestId:guid}/items", ListDraftItemsAsync)
            .WithName("ListClaimDraftItems").RequirePermission(TenantOperations.ReadClaimDrafts);
        claims.MapPut("{requestId:guid}/items", ReplaceDraftItemsAsync)
            .WithName("ReplaceClaimDraftItems").RequirePermission(TenantOperations.ManageClaimDrafts);
        claims.MapPut("{requestId:guid}/referral-destination", SetReferralDestinationAsync)
            .WithName("SetClaimReferralDestination").RequirePermission(TenantOperations.ManageClaimDrafts);
        claims.MapPut("{requestId:guid}/policy-slot", SetPolicySlotAsync)
            .WithName("SetClaimPolicySlot").RequirePermission(TenantOperations.ManageClaimDrafts);
        claims.MapGet("financial-summary", GetCaseFinancialSummaryAsync)
            .WithName("GetCaseFinancialSummary").RequirePermission(TenantOperations.ReadClaimFinancials);
        claims.MapGet("{requestId:guid}/financial-summary", GetFinancialSummaryAsync)
            .WithName("GetClaimFinancialSummary").RequirePermission(TenantOperations.ReadClaimFinancials);
        claims.MapGet("{requestId:guid}/approved-amount/history", GetApprovedAmountHistoryAsync)
            .WithName("GetApprovedAmountHistory").RequirePermission(TenantOperations.ReadClaimFinancials);
        claims.MapGet("{requestId:guid}/payments", ListPaymentsAsync)
            .WithName("ListClaimPayments").RequirePermission(TenantOperations.ReadClaimFinancials);
        claims.MapPost("{requestId:guid}/payments/verified", RecordVerifiedPaymentAsync)
            .WithName("RecordVerifiedExternalPayment").RequirePermission(TenantOperations.ReadClaimFinancials)
            .RequirePermission(TenantOperations.RecordVerifiedExternalPayment);
        claims.MapPost("{requestId:guid}/payments/unverified", ReportExternalPaymentAsync)
            .WithName("ReportUnverifiedExternalPayment").RequirePermission(TenantOperations.ReadClaimFinancials)
            .RequirePermission(TenantOperations.ReportUnverifiedExternalPayments);
        claims.MapGet("{requestId:guid}/payments/{paymentId:guid}/history", GetPaymentHistoryAsync)
            .WithName("GetClaimPaymentHistory").RequirePermission(TenantOperations.ReadClaimFinancials);
        claims.MapPost("{requestId:guid}/payments/{paymentId:guid}/correction", CorrectPaymentAsync)
            .WithName("CorrectClaimExternalPayment").RequirePermission(TenantOperations.ReadClaimFinancials)
            .RequirePermission(TenantOperations.CorrectExternalPayments);
        claims.MapPost("{requestId:guid}/payments/{paymentId:guid}/void", VoidPaymentAsync)
            .WithName("VoidClaimExternalPayment").RequirePermission(TenantOperations.ReadClaimFinancials)
            .RequirePermission(TenantOperations.VoidExternalPayments);
        claims.MapPost("{requestId:guid}/payments/{paymentId:guid}/discrepancies", ReportPaymentDiscrepancyAsync)
            .WithName("ReportClaimPaymentDiscrepancy").RequirePermission(TenantOperations.ReadClaimFinancials)
            .RequirePermission(TenantOperations.ReportPaymentDiscrepancies);
        claims.MapGet("{requestId:guid}/payments/{paymentId:guid}/discrepancies", ListPaymentDiscrepanciesAsync)
            .WithName("ListClaimPaymentDiscrepancies").RequirePermission(TenantOperations.ReadClaimFinancials);
        claims.MapPost("{requestId:guid}/payments/{paymentId:guid}/discrepancies/{discrepancyId:guid}/investigation", StartDiscrepancyInvestigationAsync)
            .WithName("StartClaimPaymentDiscrepancyInvestigation").RequirePermission(TenantOperations.ReadClaimFinancials)
            .RequirePermission(TenantOperations.ReportPaymentDiscrepancies);
        claims.MapPost("{requestId:guid}/payments/{paymentId:guid}/discrepancies/{discrepancyId:guid}/resolution", ResolvePaymentDiscrepancyAsync)
            .WithName("ResolveClaimPaymentDiscrepancy").RequirePermission(TenantOperations.ReadClaimFinancials)
            .RequirePermission(TenantOperations.ResolvePaymentDiscrepancies);
    }

    private static async Task<IResult> ListAsync(Guid caseId, int? offset, ICaseDirectory cases, ClmDbContext database,
        HttpContext http, IAuthorizationService authorization,
        CancellationToken cancellationToken)
    {
        if (await cases.FindAsync(caseId, cancellationToken) is null)
        {
            return Unavailable();
        }

        int skip = offset ?? 0;
        if (skip < 0 || skip > int.MaxValue - ListLimit)
            return ApiProblem.InvalidFields(new Dictionary<string, string[]> { ["offset"] = ["Invalid offset."] });
        List<ClaimDraftSummary> items = await database.Requests.AsNoTracking()
            .Where(x => x.CaseId == caseId)
            .OrderByDescending(x => x.CreatedAt).ThenBy(x => x.RequestId)
            .Skip(skip).Take(ListLimit + 1)
            .Select(x => new ClaimDraftSummary(x.RequestId, x.State, x.CreatedAt, x.UpdatedAt,
                database.Versions.Where(v => v.OwnerTenantId == x.OwnerTenantId && v.CaseId == caseId && v.RequestId == x.RequestId)
                    .Max(v => (int?)v.VersionNumber)))
            .ToListAsync(cancellationToken);
        async Task<bool> AllowsAsync(TenantOperation operation) =>
            (await authorization.AuthorizeAsync(http.User, http, new TenantPermissionRequirement(operation))).Succeeded;

        var permissions = new ClaimDraftPermissions(
            await AllowsAsync(TenantOperations.ManageClaimDrafts),
            await AllowsAsync(TenantOperations.SubmitClaimRequests),
            await AllowsAsync(TenantOperations.ReviseClaimRequests),
            await AllowsAsync(TenantOperations.CreateClaimReplacements),
            await AllowsAsync(TenantOperations.ReadClaimFinancials))
        {
            CancelDraft = await AllowsAsync(TenantOperations.CancelClaimDrafts),
            CancellationEvidenceConfigured = http.RequestServices.GetService<IClaimCancellationAuthority>() is not null,
            Object = await AllowsAsync(TenantOperations.RegisterClaimObjections),
            ReviewObjection = await AllowsAsync(TenantOperations.ReviewClaimObjections),
            ObjectionEvidenceConfigured = http.RequestServices.GetService<IObjectionDeterminationEvidence>() is not null,
            RecordDisposition = await AllowsAsync(TenantOperations.RecordClaimDisposition),
            DispositionEvidenceConfigured = http.RequestServices.GetService<IClaimDispositionEvidence>() is not null,
            RecordPayment = await AllowsAsync(TenantOperations.RecordVerifiedExternalPayment),
            PaymentEvidenceConfigured = http.RequestServices.GetService<IVerifiedExternalPaymentEvidence>() is not null,
            ReportExternalPayment = await AllowsAsync(TenantOperations.ReportUnverifiedExternalPayments),
            CorrectPayment = await AllowsAsync(TenantOperations.CorrectExternalPayments),
            VoidPayment = await AllowsAsync(TenantOperations.VoidExternalPayments),
            PaymentChangeEvidenceConfigured = http.RequestServices.GetService<IPaymentChangeEvidence>() is not null,
            ReportDiscrepancy = await AllowsAsync(TenantOperations.ReportPaymentDiscrepancies),
            ResolveDiscrepancy = await AllowsAsync(TenantOperations.ResolvePaymentDiscrepancies),
            DiscrepancyEvidenceConfigured = http.RequestServices.GetService<IPaymentDiscrepancyEvidence>() is not null,
        };
        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new ClaimDraftList(items.Take(ListLimit).ToArray(), permissions,
            items.Count > ListLimit ? skip + ListLimit : null));
    }

    private static async Task<IResult> GetAsync(Guid caseId, Guid requestId, HttpContext http, ClmDbContext database,
        CancellationToken cancellationToken)
    {
        CurrentDraft? result = await ReadDraftAsync(database, caseId, requestId, cancellationToken);
        if (result is null)
        {
            return Unavailable();
        }

        SetETag(http, VersionOf(result.Request));
        return Results.Ok(Detail(result.Request, result.Version));
    }

    private static Task<CurrentDraft?> ReadDraftAsync(ClmDbContext database, Guid caseId, Guid requestId,
        CancellationToken cancellationToken) =>
        (from request in database.Requests.AsNoTracking()
         join version in database.Versions.AsNoTracking()
             on new { request.OwnerTenantId, request.CaseId, request.RequestId }
             equals new { version.OwnerTenantId, version.CaseId, version.RequestId }
         where request.CaseId == caseId && request.RequestId == requestId
         orderby version.VersionNumber descending
         select new CurrentDraft(request, version)).FirstOrDefaultAsync(cancellationToken);

    private static Task<ClaimVersion> CurrentVersionAsync(ClmDbContext database, Guid caseId, Guid requestId,
        CancellationToken cancellationToken) =>
        database.Versions.Where(x => x.CaseId == caseId && x.RequestId == requestId)
            .OrderByDescending(x => x.VersionNumber).FirstAsync(cancellationToken);

    private static bool CanEditClaim(string state) => state is Draft or "Revising";

    private static async Task<IResult> HistoryAsync(Guid caseId, Guid requestId, int? offset, int? limit,
        ClmDbContext database, IResourceActivity activity, CancellationToken cancellationToken)
    {
        int skip = offset ?? 0;
        int take = limit ?? ListLimit;
        if (skip < 0 || take is < 1 or > ListLimit || skip > int.MaxValue - take)
        {
            return ApiProblem.InvalidFields(new Dictionary<string, string[]>
            {
                ["pagination"] = ["Offset must be non-negative and limit must be between 1 and 100."],
            });
        }

        if (!await database.Requests.AnyAsync(x => x.CaseId == caseId && x.RequestId == requestId, cancellationToken))
        {
            return Unavailable();
        }

        IReadOnlyList<ResourceActivity> items = await activity.ReadAsync(
            ResourceKind, requestId, skip, take + 1, cancellationToken);
        int? nextOffset = items.Count > take ? skip + take : null;
        return Results.Ok(new ClaimHistory([.. items.Take(take)], nextOffset));
    }

    private static async Task<IResult> CreateAsync(Guid caseId, HttpContext http, ClmDbContext database,
        ICaseDirectory cases, ICurrentTenant tenant, IAuditTrail audit, IOperationLedger ledger,
        TimeProvider clock, CancellationToken cancellationToken)
    {
        if (IdempotencyKeyProblem(http, out string key) is { } invalid)
        {
            return invalid;
        }

        TenantContext actor = Tenant(tenant);
        IdempotencyScope scope = new(CreateAction, InitialVersion, actor, $"case:{caseId:N}", key);
        if (await ledger.FindReceiptAsync(scope, cancellationToken) is { } stored)
        {
            return await ReplayAsync(caseId, stored, http, database, cancellationToken);
        }

        await using IDbContextTransaction transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        DbTransaction shared = transaction.GetDbTransaction();
        if (await cases.LockAsync(caseId, shared, cancellationToken) is not { } target)
        {
            return Unavailable();
        }

        if (await ledger.FindReceiptAsync(scope, cancellationToken) is { } concurrentReceipt)
        {
            return await ReplayAsync(caseId, concurrentReceipt, http, database, cancellationToken);
        }

        if (target.State != "Open")
        {
            return Conflict("case_not_open");
        }

        DateTimeOffset now = clock.GetUtcNow();
        ClaimRequest request = new()
        {
            OwnerTenantId = actor.TenantId, CaseId = caseId, RequestId = Guid.NewGuid(), CreatedAt = now, UpdatedAt = now,
        };
        ClaimVersion version = new()
        {
            OwnerTenantId = actor.TenantId, CaseId = caseId, RequestId = request.RequestId, VersionNumber = InitialVersion,
        };
        database.Add(request);
        database.Add(version);
        await database.SaveChangesAsync(cancellationToken);
        await RecordAsync(shared, request, actor, CreateAction, DraftCreated, audit, ledger, cancellationToken);

        string tag = VersionOf(request);
        byte[] fingerprint = SHA256.HashData("ClaimDraft.Create"u8);
        IdempotencyReceipt receipt = new(fingerprint, ResourceKind, request.RequestId, tag);
        if (!await ledger.TryRecordReceiptAsync(shared, scope, receipt, cancellationToken))
        {
            return Conflict("operation_in_progress");
        }

        await transaction.CommitAsync(cancellationToken);
        return Created(http, Detail(request, version), tag);
    }

    private static async Task<IResult> ReplayAsync(Guid caseId, IdempotencyReceipt receipt, HttpContext http,
        ClmDbContext database, CancellationToken cancellationToken)
    {
        DateTimeOffset? createdAt = await database.Requests.AsNoTracking()
            .Where(x => x.CaseId == caseId && x.RequestId == receipt.EffectId)
            .Select(x => (DateTimeOffset?)x.CreatedAt).SingleOrDefaultAsync(cancellationToken);
        if (createdAt is not { } created)
        {
            return Unavailable();
        }

        http.Response.Headers["Idempotency-Replayed"] = "true";
        return Created(http, new ClaimDraftDetail(caseId, receipt.EffectId, Draft, created, created,
            InitialVersion, null, null, null, null), receipt.EffectVersion);
    }

    private static async Task<IResult> UpdateAsync(Guid caseId, Guid requestId, ClaimDraftInput body, HttpContext http,
        ClmDbContext database, ICaseDirectory cases, IApprovedAssessmentReports reports, ICurrentTenant tenant,
        IAuditTrail audit, IOperationLedger ledger, TimeProvider clock, CancellationToken cancellationToken)
    {
        Dictionary<string, string[]> errors = Validate(body);
        if (errors.Count != 0)
        {
            return ApiProblem.InvalidFields(errors);
        }

        await using IDbContextTransaction transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        DbTransaction shared = transaction.GetDbTransaction();
        CaseStatus? parent = await cases.LockAsync(caseId, shared, cancellationToken);
        ClaimRequest? request = await database.Requests
            .SingleOrDefaultAsync(x => x.CaseId == caseId && x.RequestId == requestId, cancellationToken);
        if (request is null || parent is null)
        {
            return Unavailable();
        }

        if (Precondition(http, request) is { } refusal)
        {
            return refusal;
        }
        if (parent.State != "Open" || !CanEditClaim(request.State))
        {
            return Conflict("claim_not_editable");
        }

        if (body.RecipientPartyId is { } party && !await cases.AreAllPartiesAsync(caseId, [party], cancellationToken))
        {
            errors["recipientPartyId"] = ["Must identify a party of this case."];
        }
        if (body.AssessmentAssignmentId is { } assignmentId && !await reports.IsApprovedAsync(
                caseId, assignmentId, body.AssessmentReportVersion!.Value, cancellationToken))
        {
            errors["assessmentReportVersion"] = ["Must identify an approved report version of this case."];
        }
        if (errors.Count > 0)
        {
            return ApiProblem.InvalidFields(errors);
        }

        ClaimVersion version = await CurrentVersionAsync(database, caseId, requestId, cancellationToken);
        if (request.State == "Revising" && body.ClaimKind != version.ClaimKind)
        {
            return Conflict("claim_revision_kind_fixed");
        }
        version.ClaimKind = body.ClaimKind;
        version.RecipientPartyId = body.RecipientPartyId;
        version.AssessmentAssignmentId = body.AssessmentAssignmentId;
        version.AssessmentReportVersion = body.AssessmentReportVersion;
        return await SaveDraftChangeAsync(transaction, database, request, version, http, Tenant(tenant),
            UpdateAction, DraftUpdated, audit, ledger, clock, cancellationToken);
    }

    private static async Task<IResult> CancelAsync(Guid caseId, Guid requestId, ClaimCancellationInput body,
        HttpContext http, ClmDbContext database, ICaseDirectory cases, ICurrentTenant tenant, IAuditTrail audit,
        IOperationLedger ledger, TimeProvider clock, CancellationToken cancellationToken)
    {
        string? reason = body.Reason?.Trim();
        if (reason is not { Length: > 0 and <= 500 } || reason.Any(char.IsControl))
        {
            return ApiProblem.InvalidFields(new Dictionary<string, string[]>
            {
                ["reason"] = ["Required, maximum 500 characters, without control characters."],
            });
        }

        await using IDbContextTransaction transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        DbTransaction shared = transaction.GetDbTransaction();
        CaseStatus? parent = await cases.LockAsync(caseId, shared, cancellationToken);
        ClaimRequest? request = await database.Requests
            .SingleOrDefaultAsync(x => x.CaseId == caseId && x.RequestId == requestId, cancellationToken);
        if (request is null || parent is null)
        {
            return Unavailable();
        }
        if (Precondition(http, request) is { } refusal)
        {
            return refusal;
        }
        if (parent.State != "Open" || request.State != Draft)
        {
            return Conflict("claim_not_cancellable");
        }

        TenantContext actor = Tenant(tenant);
        if (http.RequestServices.GetService<IClaimCancellationAuthority>() is not { } authority
            || !await authority.IsAuthorizedAsync(actor, caseId, requestId, VersionOf(request), shared, cancellationToken))
        {
            return new ApiProblem(StatusCodes.Status403Forbidden, "claim_cancellation_evidence_required");
        }

        ClaimVersion version = await database.Versions.SingleAsync(x => x.CaseId == caseId && x.RequestId == requestId
            && x.VersionNumber == InitialVersion, cancellationToken);
        request.State = Cancelled;
        request.CancellationReason = reason;
        return await SaveDraftChangeAsync(transaction, database, request, version, http, actor,
            TenantOperations.CancelClaimDrafts.Code, DraftCancelled, audit, ledger, clock, cancellationToken);
    }

    private static async Task<IResult> SaveDraftChangeAsync(IDbContextTransaction transaction, ClmDbContext database,
        ClaimRequest request, ClaimVersion version, HttpContext http, TenantContext actor, string action,
        string eventType, IAuditTrail audit, IOperationLedger ledger, TimeProvider clock,
        CancellationToken cancellationToken, object? responseBody = null)
    {
        request.UpdatedAt = clock.GetUtcNow();
        database.Entry(request).Property(x => x.UpdatedAt).IsModified = true;
        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Stale();
        }
        await RecordAsync(transaction.GetDbTransaction(), request, actor, action, eventType, audit, ledger,
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        SetETag(http, VersionOf(request));
        return Results.Ok(responseBody ?? Detail(request, version));
    }

    internal static Dictionary<string, string[]> Validate(ClaimDraftInput body)
    {
        Dictionary<string, string[]> errors = [];
        if (body.ClaimKind is not (null or "Financial" or "Bodily"))
        {
            errors["claimKind"] = ["Must be Financial or Bodily."];
        }
        if (body.RecipientPartyId == Guid.Empty)
        {
            errors["recipientPartyId"] = ["Must be a non-empty identifier."];
        }
        if (body.AssessmentAssignmentId is not null || body.AssessmentReportVersion is not null)
        {
            if (body.ClaimKind != "Financial" || body.AssessmentAssignmentId is null || body.AssessmentAssignmentId == Guid.Empty
                || body.AssessmentReportVersion is not > 0)
            {
                errors["assessmentReportVersion"] = ["An assignment and a positive report version can be selected for a financial claim."];
            }
        }
        return errors;
    }

    private static async Task RecordAsync(DbTransaction transaction, ClaimRequest request, TenantContext actor,
        string action, string eventType, IAuditTrail audit, IOperationLedger ledger, CancellationToken cancellationToken)
    {
        await audit.AppendAsync(transaction, new AuditEffect(action, actor.AccountId, actor.TenantId, actor.OrganizationId,
            ResourceKind, request.RequestId) { ResourceVersion = VersionOf(request) }, cancellationToken);
        await ledger.EnqueueAsync(transaction, new OutboxMessage(actor.TenantId, ResourceKind, request.RequestId,
            BinaryPrimitives.ReadInt64BigEndian(request.RowVersion), eventType), cancellationToken);
    }

    private static ClaimDraftDetail Detail(ClaimRequest request, ClaimVersion version) => new(
        request.CaseId, request.RequestId, request.State, request.CreatedAt, request.UpdatedAt, version.VersionNumber,
        version.ClaimKind, version.RecipientPartyId, version.AssessmentAssignmentId, version.AssessmentReportVersion,
        request.CancellationReason, version.InsurerOrganizationId, version.RevisionReason, request.ReplacesRequestId, request.ReplacementReason,
        SelectedPolicySlot(version));

    private static IResult Created(HttpContext http, ClaimDraftDetail body, string version)
    {
        SetETag(http, version);
        return Results.Created($"/api/cases/{body.CaseId}/claims/{body.RequestId}", body);
    }

    private static TenantContext Tenant(ICurrentTenant tenant) => tenant.Context
        ?? throw new InvalidOperationException("The endpoint needs a tenant context.");
    private static string VersionOf(ClaimRequest request) => Base64Url.EncodeToString(request.RowVersion);
    private static string Quoted(string version) => $"\"{version}\"";
    private static ApiProblem? Precondition(HttpContext http, ClaimRequest request)
    {
        var condition = http.Request.Headers.IfMatch;
        if (condition.Count == 0)
        {
            return new ApiProblem(StatusCodes.Status428PreconditionRequired);
        }
        return condition.Count == 1 && string.Equals(condition[0], Quoted(VersionOf(request)), StringComparison.Ordinal)
            ? null : Stale();
    }

    private static void SetETag(HttpContext http, string version) => http.Response.Headers.ETag = Quoted(version);

    private static ApiProblem? IdempotencyKeyProblem(HttpContext http, out string key)
    {
        const string Header = "Idempotency-Key";
        key = "";
        if (http.Request.Headers[Header] is not [{ } value])
        {
            return new ApiProblem(StatusCodes.Status400BadRequest, "idempotency_key_required");
        }

        if (value.Length is < 8 or > 128 || value.Any(x => !char.IsAsciiLetterOrDigit(x) && x is not ('-' or '_')))
        {
            return ApiProblem.InvalidFields(new Dictionary<string, string[]>
            {
                [Header] = ["Must be 8 to 128 ASCII letters, digits, hyphens or underscores."],
            });
        }

        key = value;
        return null;
    }

    private static ApiProblem Unavailable() => new(StatusCodes.Status404NotFound);
    private static ApiProblem Conflict(string code) => new(StatusCodes.Status409Conflict, code);
    private static ApiProblem Stale() => new(StatusCodes.Status412PreconditionFailed);

    private sealed record CurrentDraft(ClaimRequest Request, ClaimVersion Version);
}

internal sealed record ClaimDraftInput(string? ClaimKind, Guid? RecipientPartyId, Guid? AssessmentAssignmentId,
    int? AssessmentReportVersion);
internal sealed record ClaimDraftSummary(Guid RequestId, string State, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt,
    int? VersionNumber);
internal sealed record ClaimDraftList(IReadOnlyList<ClaimDraftSummary> Items, ClaimDraftPermissions Permissions, int? NextOffset);
internal sealed record ClaimDraftPermissions(bool Manage, bool Submit, bool Revise, bool Replace, bool ReadFinance)
{
    public bool CancelDraft { get; init; }
    public bool CancellationEvidenceConfigured { get; init; }
    public bool Object { get; init; }
    public bool ReviewObjection { get; init; }
    public bool ObjectionEvidenceConfigured { get; init; }
    public bool RecordDisposition { get; init; }
    public bool DispositionEvidenceConfigured { get; init; }
    public bool RecordPayment { get; init; }
    public bool PaymentEvidenceConfigured { get; init; }
    public bool ReportExternalPayment { get; init; }
    public bool CorrectPayment { get; init; }
    public bool VoidPayment { get; init; }
    public bool PaymentChangeEvidenceConfigured { get; init; }
    public bool ReportDiscrepancy { get; init; }
    public bool ResolveDiscrepancy { get; init; }
    public bool DiscrepancyEvidenceConfigured { get; init; }
}
internal sealed record ClaimDraftDetail(Guid CaseId, Guid RequestId, string State, DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt, int VersionNumber, string? ClaimKind, Guid? RecipientPartyId,
    Guid? AssessmentAssignmentId, int? AssessmentReportVersion,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? CancellationReason = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? InsurerOrganizationId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? RevisionReason = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? ReplacesRequestId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ReplacementReason = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CasePolicySlot? PolicySlot = null);
internal sealed record ClaimCancellationInput(string? Reason);
internal sealed record ClaimHistory(IReadOnlyList<ResourceActivity> Items, int? NextOffset);
