using InsuranceClaims.Modules.Clm.Persistence;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Shared.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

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

    private static async Task<IResult> ListAsync(int? offset, int? limit, HttpContext http, ClmDbContext database,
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

        InsurerContext actor = current.Context!;
        IReadOnlyList<InsurerRelationshipAccess> active = await relationships.ListActiveRelationshipsForInsurerAsync(
            actor.OrganizationId, cancellationToken);
        List<InsurerReferralSummary> items = await Visible(database, actor.OrganizationId, active)
            .OrderByDescending(x => x.SubmittedAt).ThenBy(x => x.ReferralId).Skip(skip).Take(count + 1)
            .Select(x => new InsurerReferralSummary(x.ReferralId, x.ClaimVersionNumber, x.SubmittedAt))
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
            .Select(x => x.RowVersion).SingleAsync(cancellationToken);
        http.Response.Headers.CacheControl = "no-store";
        SetTag(http, claim);
        string? recorded = await database.ReviewEvents.IgnoreQueryFilters([TenantIsolation.FilterName])
            .Where(x => x.OwnerTenantId == referral.OwnerTenantId && x.ReferralId == referralId)
            .OrderByDescending(x => x.Sequence).Select(x => x.Outcome).FirstOrDefaultAsync(cancellationToken);
        return Results.Ok(new InsurerReferralDetail(referral.ReferralId, referral.ClaimVersionNumber, referral.SubmittedAt,
            recorded ?? "Submitted"));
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

    private static Task RecordReadAsync(IDisclosureAudit audit, InsurerContext actor, Guid? tenantId, string resourceKind,
        Guid resourceId, CancellationToken cancellationToken) =>
        audit.RecordDisclosureAsync(new AuditEffect(TenantOperations.ReadInsurerClaimReferrals.Code,
            actor.AccountId, tenantId, actor.OrganizationId, resourceKind, resourceId)
        {
            AuditKind = "SensitiveAccess",
        }, cancellationToken);
}

internal sealed record InsurerReferralSummary(Guid ReferralId, int ClaimVersionNumber, DateTimeOffset SubmittedAt);
internal sealed record InsurerReferralDetail(Guid ReferralId, int ClaimVersionNumber, DateTimeOffset SubmittedAt, string State);
