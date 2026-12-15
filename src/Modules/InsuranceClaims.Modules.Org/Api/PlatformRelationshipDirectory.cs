using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Org.Api;

internal static partial class PlatformOrganizationEndpoints
{
    private static async Task<IResult> ListRelationshipsAsync(int? page, HttpContext http, OrgDbContext database,
        IDisclosureAudit audit, CancellationToken token)
    {
        if (page is < 1 or > int.MaxValue / PageSize)
        {
            return ApiProblem.InvalidFields(new Dictionary<string, string[]> { ["page"] = ["Invalid page number."] });
        }

        int pageNumber = page ?? 1;
        List<PlatformRelationship> items = await RelationshipDirectoryPage(database, pageNumber).ToListAsync(token);
        bool more = items.Count > PageSize;
        if (more)
        {
            items.RemoveAt(PageSize);
        }

        await audit.RecordDisclosureAsync(
            new AuditEffect("PlatformRelationship.List", Actor(http), null, null, "OrganizationRelationshipDirectory", Guid.Empty)
            {
                AuditKind = "SensitiveAccess",
            }, token);
        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new { items, nextPage = more ? pageNumber + 1 : (int?)null });
    }

    internal static IQueryable<PlatformRelationship> RelationshipDirectoryPage(OrgDbContext database, int page) =>
        (from relationship in database.OrganizationRelationships.AsNoTracking()
         join brokerage in database.Organizations on relationship.BrokerageOrganizationId equals brokerage.OrganizationId
         join insurer in database.Organizations on relationship.InsurerOrganizationId equals insurer.OrganizationId
         orderby brokerage.DisplayName, insurer.DisplayName, relationship.OrganizationRelationshipId
         select new PlatformRelationship(relationship.OrganizationRelationshipId, brokerage.OrganizationId, brokerage.DisplayName,
             insurer.OrganizationId, insurer.DisplayName, relationship.ProposalVersionId, relationship.RelationshipState,
             relationship.EffectiveFrom, relationship.EffectiveUntil))
        .Skip((page - 1) * PageSize).Take(PageSize + 1);
}

internal sealed record PlatformRelationship(Guid RelationshipId, Guid BrokerageOrganizationId, string BrokerageName,
    Guid InsurerOrganizationId, string InsurerName, Guid ProposalVersionId, string RecordedState,
    DateTimeOffset? EffectiveFrom, DateTimeOffset? EffectiveUntil);
