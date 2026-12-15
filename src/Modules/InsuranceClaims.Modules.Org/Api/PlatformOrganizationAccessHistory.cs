using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Org.Api;

internal static partial class PlatformOrganizationEndpoints
{
    private static async Task<IResult> ListAccessHistoryAsync(string organizationId, int? page, HttpContext http,
        OrgDbContext database, IDisclosureAudit audit, CancellationToken token)
    {
        if (page is < 1 or > int.MaxValue / PageSize)
        {
            return ApiProblem.InvalidFields(new Dictionary<string, string[]> { ["page"] = ["Invalid page number."] });
        }

        if (!Guid.TryParse(organizationId, out Guid id) || id == Guid.Empty)
        {
            return Unavailable();
        }

        var organization = await Details(database).Where(x => x.OrganizationId == id)
            .Select(x => new { x.TenantId }).SingleOrDefaultAsync(token);
        if (organization is null)
        {
            return Unavailable();
        }

        int pageNumber = page ?? 1;
        List<OrganizationAccessDecision> items = await AccessHistoryPage(database, id, pageNumber)
            .ToListAsync(token);
        bool more = items.Count > PageSize;
        if (more)
        {
            items.RemoveAt(PageSize);
        }

        await audit.RecordDisclosureAsync(
            new AuditEffect("PlatformOrganization.ReadAccessHistory", Actor(http), organization.TenantId,
                null, ResourceKind, id) { AuditKind = "SensitiveAccess" }, token);
        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new { items, nextPage = more ? pageNumber + 1 : (int?)null });
    }

    internal static IQueryable<OrganizationAccessDecision> AccessHistoryPage(OrgDbContext database, Guid organizationId, int page) =>
        database.OrganizationAccessChanges.AsNoTracking()
            .Where(x => x.OrganizationId == organizationId)
            .OrderByDescending(x => x.OccurredAt).ThenByDescending(x => x.ChangeId)
            .Skip((page - 1) * PageSize).Take(PageSize + 1)
            .Select(x => new OrganizationAccessDecision(x.ChangeId, x.AccessState, x.SuspensionKind,
                x.DecisionReference, x.ActorAccountId, x.OccurredAt));
}

internal sealed record OrganizationAccessDecision(Guid ChangeId, string AccessState, string SuspensionKind,
    Guid DecisionReference, Guid ActorAccountId, DateTimeOffset OccurredAt);
