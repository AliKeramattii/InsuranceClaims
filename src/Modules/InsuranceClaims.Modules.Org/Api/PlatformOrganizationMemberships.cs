using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Org.Api;

internal static partial class PlatformOrganizationEndpoints
{
    private static async Task<IResult> ListMembershipsAsync(string organizationId, int? page, HttpContext http,
        OrgDbContext database, IStaffAccountDirectory accounts, IDisclosureAudit audit, TimeProvider clock,
        CancellationToken token)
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
        List<Membership> memberships = await MembershipDirectoryPage(database, id, pageNumber).ToListAsync(token);
        bool more = memberships.Count > PageSize;
        if (more)
        {
            memberships.RemoveAt(PageSize);
        }

        PlatformOrganizationMembership[] items = [];
        if (memberships.Count > 0)
        {
            ILookup<Guid, string> roles = await MemberEndpoints.RolesOfAsync(database, id,
                [.. memberships.Select(x => x.MembershipId)], clock.GetUtcNow(), token);
            IReadOnlyDictionary<Guid, string> logins = await accounts.FindLoginsAsync(
                [.. memberships.Select(x => x.AccountId)], token);
            items = [.. memberships.Select(x => new PlatformOrganizationMembership(
                x.MembershipId, x.AccountId, logins.GetValueOrDefault(x.AccountId), x.MembershipState,
                [.. roles[x.MembershipId].Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)],
                x.EffectiveFrom, x.EffectiveUntil))];
        }

        await audit.RecordDisclosureAsync(
            new AuditEffect("PlatformOrganization.ListMemberships", Actor(http), organization.TenantId, null,
                ResourceKind, id) { AuditKind = "SensitiveAccess" }, token);
        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new { items, nextPage = more ? pageNumber + 1 : (int?)null });
    }

    internal static IQueryable<Membership> MembershipDirectoryPage(OrgDbContext database, Guid organizationId, int page) =>
        database.Memberships.AsNoTracking()
            .Where(x => x.OrganizationId == organizationId)
            .OrderBy(x => x.EffectiveFrom).ThenBy(x => x.MembershipId)
            .Skip((page - 1) * PageSize).Take(PageSize + 1);
}

internal sealed record PlatformOrganizationMembership(Guid MembershipId, Guid AccountId, string? LoginIdentifier,
    string State, IReadOnlyList<string> Roles, DateTimeOffset? EffectiveFrom, DateTimeOffset? EffectiveUntil);
