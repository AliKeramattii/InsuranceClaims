using InsuranceClaims.Modules.Clm.Persistence;
using InsuranceClaims.Modules.Clm.Contracts;
using InsuranceClaims.Modules.Case.Contracts;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Shared.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace InsuranceClaims.Modules.Clm.Api;

internal static partial class InsurerReferralEndpoints
{
    private const int PageLimit = 100;

    internal static void Map(IEndpointRouteBuilder endpoints)
    {
        RouteGroupBuilder referrals = endpoints.MapGroup("/api/insurer/claim-referrals")
            .RequireInsurerPermission(TenantOperations.ReadInsurerClaimReferrals);
        referrals.MapGet("", ListAsync).WithName("ListInsurerClaimReferrals");
        referrals.MapGet("{referralId:guid}", GetAsync).WithName("GetInsurerClaimReferral");
        referrals.MapPost("{referralId:guid}/review", StartReviewAsync).WithName("StartInsurerClaimReview")
            .RequireInsurerPermission(TenantOperations.StartInsurerClaimReviews);
        referrals.MapPost("{referralId:guid}/response", RespondAsync).WithName("RecordInsurerClaimResponse")
            .RequireInsurerPermission(TenantOperations.RespondToInsurerClaimReferrals);
        referrals.MapPost("{referralId:guid}/approved-amount", ApproveAmountAsync).WithName("ApproveInitialClaimAmount")
            .RequireInsurerPermission(TenantOperations.ApproveInsurerClaimAmounts);
    }

    private static async Task<IResult> ListAsync(int? offset, int? limit, string? state, Guid? id, HttpContext http, ClmDbContext database,
        ICurrentInsurer current, IOrganizationRelationshipAuthority relationships, IDisclosureAudit audit,
        CancellationToken cancellationToken)
    {
        int skip = offset ?? 0;
        int count = limit ?? PageLimit;
        if (skip < 0 || count is < 1 or > PageLimit || skip > int.MaxValue - count)
        {
            return ApiProblem.InvalidFields(new Dictionary<string, string[]>
            {
                ["pagination"] = ["Offset must be non-negative and limit must be between 1 and 100."],
            });
        }

        if (id == Guid.Empty || state != null && !QueueStates.Contains(state, StringComparer.Ordinal))
            return new ApiProblem(400, "invalid_request");

        InsurerContext actor = current.Context!;
        IReadOnlyList<InsurerRelationshipAccess> active = await relationships.ListActiveRelationshipsForInsurerAsync(
            actor.OrganizationId, cancellationToken);
        List<InsurerReferralSummary> items = await QueueRows(database, actor.OrganizationId, active, state, id)
            .OrderByDescending(x => x.SubmittedAt).ThenBy(x => x.ReferralId).Skip(skip).Take(count + 1)
            .ToListAsync(cancellationToken);
        await RecordReadAsync(audit, actor, null, "InsurerReferralQueue", actor.OrganizationId, cancellationToken);
        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new { items = items.Take(count), nextOffset = items.Count > count ? (int?)(skip + count) : null });
    }

    private static async Task<IResult> GetAsync(Guid referralId, HttpContext http, ClmDbContext database,
        ICurrentInsurer current, IOrganizationRelationshipAuthority relationships, IDisclosureAudit audit,
        CancellationToken cancellationToken)
    {
        InsurerContext actor = current.Context!;
        IReadOnlyList<InsurerRelationshipAccess> active = await relationships.ListActiveRelationshipsForInsurerAsync(
            actor.OrganizationId, cancellationToken);
        ClaimReferral? referral = await Visible(database, actor.OrganizationId, active).Where(x => x.ReferralId == referralId)
            .SingleOrDefaultAsync(cancellationToken);
        if (referral is null)
        {
            return new ApiProblem(StatusCodes.Status404NotFound);
        }

        await RecordReadAsync(audit, actor, referral.OwnerTenantId, "ClaimReferral", referralId, cancellationToken);
        var claim = await database.Requests.IgnoreQueryFilters([TenantIsolation.FilterName])
            .Where(x => x.OwnerTenantId == referral.OwnerTenantId && x.CaseId == referral.CaseId && x.RequestId == referral.RequestId)
            .Select(x => new { x.RowVersion, x.State }).SingleAsync(cancellationToken);
        var versions = database.Versions.IgnoreQueryFilters([TenantIsolation.FilterName]).AsNoTracking()
            .Where(x => x.OwnerTenantId == referral.OwnerTenantId && x.CaseId == referral.CaseId && x.RequestId == referral.RequestId);
        bool currentVersion = !await versions.AnyAsync(x => x.VersionNumber > referral.ClaimVersionNumber, cancellationToken);
        var submitted = await versions.Where(x => x.VersionNumber == referral.ClaimVersionNumber)
            .Select(x => new { x.ClaimKind, x.PolicySide, x.PolicyCoverage, x.AssessmentAssignmentId, x.AssessmentReportVersion })
            .SingleAsync(cancellationToken);
        var basis = new InsurerReferralBasis(submitted.ClaimKind,
            submitted.PolicySide is { } side && submitted.PolicyCoverage is { } coverage ? new CasePolicySlot(side, coverage) : null,
            submitted.AssessmentAssignmentId, submitted.AssessmentReportVersion);
        http.Response.Headers.CacheControl = "no-store";
        SetTag(http, claim.RowVersion);
        var history = await database.ReviewEvents.IgnoreQueryFilters([TenantIsolation.FilterName])
            .Where(x => x.OwnerTenantId == referral.OwnerTenantId && x.ReferralId == referralId)
            .OrderBy(x => x.Sequence).Select(x => new InsurerReferralEvent(x.Outcome, x.Reason, x.OccurredAt))
            .ToListAsync(cancellationToken);
        string state = history.LastOrDefault()?.Outcome ?? "Submitted";
        bool mayApprove = await http.AllowsInsurerOperationAsync(TenantOperations.ApproveInsurerClaimAmounts);
        decimal? amount = mayApprove
            ? await database.AmountDecisions.IgnoreQueryFilters([TenantIsolation.FilterName])
                .Where(x => x.OwnerTenantId == referral.OwnerTenantId && x.ReferralId == referralId
                    && x.ClaimVersionNumber == referral.ClaimVersionNumber)
                .OrderByDescending(x => x.VersionNumber).Select(x => (decimal?)x.AmountRials).FirstOrDefaultAsync(cancellationToken)
            : null;
        var permissions = new InsurerReferralPermissions(
            currentVersion && state == "Submitted" && claim.State == state
                && await http.AllowsInsurerOperationAsync(TenantOperations.StartInsurerClaimReviews),
            currentVersion && state == "UnderReview" && claim.State == state
                && await http.AllowsInsurerOperationAsync(TenantOperations.RespondToInsurerClaimReferrals),
            currentVersion && state == "Accepted" && claim.State == state && amount is null && mayApprove,
            mayApprove && http.RequestServices.GetService<IApprovedAmountEvidence>() is not null);
        return Results.Ok(new InsurerReferralDetail(referral.ReferralId, referral.ClaimVersionNumber, referral.SubmittedAt,
            state, history, permissions, amount is { } rials ? ClaimFinancialSummary.Rials(rials) : null, basis));
    }

    // The insurer workspace never adopts a brokerage tenant. Only this organization-scoped
    // projection can read across owners, and the same approved relationship version must still apply.
    internal static IQueryable<ClaimReferral> Visible(ClmDbContext database, Guid insurerOrganizationId,
        IReadOnlyList<InsurerRelationshipAccess> active)
    {
        string[] proofKeys = [.. active.Select(x => $"{x.BrokerageTenantId:D}:{x.RelationshipId:D}:{x.ProposalVersionId:D}")];
        return database.Referrals.IgnoreQueryFilters([TenantIsolation.FilterName]).AsNoTracking()
            .Where(x => x.InsurerOrganizationId == insurerOrganizationId
                && proofKeys.Contains(x.OwnerTenantId.ToString().ToLower() + ":" + x.RelationshipId.ToString().ToLower()
                    + ":" + x.RelationshipProposalVersionId.ToString().ToLower()));
    }

    internal static readonly IReadOnlyList<string> QueueStates = Array.AsReadOnly<string>(
        ["Submitted", "UnderReview", "Accepted", "RequiresCorrection", "AwaitingReassessment", "CorrectableRejection", "FinalRejection"]);

    internal static IQueryable<InsurerReferralSummary> QueueRows(ClmDbContext database, Guid insurerOrganizationId,
        IReadOnlyList<InsurerRelationshipAccess> active, string? state = null, Guid? id = null)
    {
        var reviews = database.ReviewEvents.IgnoreQueryFilters([TenantIsolation.FilterName]);
        var visible = Visible(database, insurerOrganizationId, active);
        if (id.HasValue) visible = visible.Where(x => x.ReferralId == id);
        var rows = visible.Select(x => new InsurerReferralSummary
        {
            ReferralId = x.ReferralId, ClaimVersionNumber = x.ClaimVersionNumber, SubmittedAt = x.SubmittedAt,
            State = reviews.Where(e => e.OwnerTenantId == x.OwnerTenantId && e.ReferralId == x.ReferralId)
                    .OrderByDescending(e => e.Sequence).Select(e => e.Outcome).FirstOrDefault() ?? "Submitted",
        });
        return state == null ? rows : rows.Where(x => x.State == state);
    }

    private static Task RecordReadAsync(IDisclosureAudit audit, InsurerContext actor, Guid? tenantId, string resourceKind,
        Guid resourceId, CancellationToken cancellationToken) =>
        audit.RecordDisclosureAsync(new AuditEffect(TenantOperations.ReadInsurerClaimReferrals.Code,
            actor.AccountId, tenantId, actor.OrganizationId, resourceKind, resourceId)
        {
            AuditKind = "SensitiveAccess",
        }, cancellationToken);
}

internal sealed record InsurerReferralSummary
{
    public Guid ReferralId { get; init; }
    public int ClaimVersionNumber { get; init; }
    public DateTimeOffset SubmittedAt { get; init; }
    public required string State { get; init; }
}
internal sealed record InsurerReferralDetail(Guid ReferralId, int ClaimVersionNumber, DateTimeOffset SubmittedAt, string State,
    IReadOnlyList<InsurerReferralEvent>? History = null, InsurerReferralPermissions? Permissions = null,
    string? ApprovedAmountRials = null, InsurerReferralBasis? Basis = null);
internal sealed record InsurerReferralBasis(string? ClaimKind, CasePolicySlot? PolicySlot,
    Guid? AssessmentAssignmentId, int? AssessmentReportVersion);
internal sealed record InsurerReferralEvent(string Outcome, string? Reason, DateTimeOffset OccurredAt);
internal sealed record InsurerReferralPermissions(bool StartReview, bool Respond, bool ApproveInitialAmount,
    bool AmountEvidenceConfigured);
