using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Org.Api;

internal static partial class PlatformOrganizationEndpoints
{
    private static async Task<IResult> ListRelationshipHistoryAsync(string relationshipId, int? page, int? pageSize,
        HttpContext http, OrgDbContext database, IDisclosureAudit audit, CancellationToken token)
    {
        if (page is < 1 or > int.MaxValue / PageSize)
        {
            return ApiProblem.InvalidFields(new Dictionary<string, string[]> { ["page"] = ["Invalid page number."] });
        }
        if (pageSize is < 1 or > PageSize)
        {
            return ApiProblem.InvalidFields(new Dictionary<string, string[]> { ["pageSize"] = ["Invalid page size."] });
        }
        if (!Guid.TryParse(relationshipId, out Guid id) || id == Guid.Empty)
        {
            return Unavailable();
        }

        var relationship = await (
            from record in database.OrganizationRelationships.AsNoTracking()
            where record.OrganizationRelationshipId == id
            join brokerageTenant in database.BrokerageTenants
                on record.BrokerageOrganizationId equals brokerageTenant.OrganizationId into brokerageTenants
            from tenant in brokerageTenants.DefaultIfEmpty()
            select new { TenantId = (Guid?)tenant.TenantId }).SingleOrDefaultAsync(token);
        if (relationship is null)
        {
            return Unavailable();
        }

        int pageNumber = page ?? 1;
        int count = pageSize ?? PageSize;
        List<RelationshipApprovalDecision> items = await RelationshipHistoryPage(database, id, pageNumber, count)
            .ToListAsync(token);
        bool more = items.Count > count;
        if (more)
        {
            items.RemoveAt(count);
        }

        await audit.RecordDisclosureAsync(
            new AuditEffect("PlatformRelationship.ReadHistory", Actor(http), relationship.TenantId, null,
                "OrganizationRelationship", id) { AuditKind = "SensitiveAccess" }, token);
        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new { relationshipId = id, items, nextPage = more ? pageNumber + 1 : (int?)null });
    }

    internal static IQueryable<RelationshipApprovalDecision> RelationshipHistoryPage(
        OrgDbContext database, Guid relationshipId, int page, int count) =>
        database.RelationshipApprovals.AsNoTracking()
            .Where(x => x.RelationshipId == relationshipId)
            .OrderByDescending(x => x.DecidedAt).ThenByDescending(x => x.RelationshipApprovalId)
            .Skip((page - 1) * count).Take(count + 1)
            .Select(x => new RelationshipApprovalDecision(x.RelationshipApprovalId, x.ProposalVersionId, x.ApprovalSide,
                x.ApprovalOutcome, x.ApproverOrganizationId, x.ApproverMembershipId, x.DecidedAt));
}

internal sealed record RelationshipApprovalDecision(Guid RelationshipApprovalId, Guid ProposalVersionId, string ApprovalSide,
    string ApprovalOutcome, Guid ApproverOrganizationId, Guid ApproverMembershipId, DateTimeOffset DecidedAt);
