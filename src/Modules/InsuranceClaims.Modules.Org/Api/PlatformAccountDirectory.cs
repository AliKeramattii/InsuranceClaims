using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Org.Api;

internal static partial class PlatformOrganizationEndpoints
{
    private static async Task<IResult> ListStaffAccountsAsync(int? page, HttpContext http,
        IPlatformStaffAccountDirectory accounts, IDisclosureAudit audit, CancellationToken token)
    {
        if (page is < 1 or > int.MaxValue / PageSize)
        {
            return ApiProblem.InvalidFields(new Dictionary<string, string[]> { ["page"] = ["Invalid page number."] });
        }

        int pageNumber = page ?? 1;
        var records = await accounts.ListAsync((pageNumber - 1) * PageSize, PageSize + 1, token);
        await audit.RecordDisclosureAsync(
            new AuditEffect("PlatformAccount.List", Actor(http), null, null, "StaffAccountDirectory", Guid.Empty)
                { AuditKind = "SensitiveAccess" }, token);
        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new { items = records.Take(PageSize), nextPage = records.Count > PageSize ? pageNumber + 1 : (int?)null });
    }

    private static async Task<IResult> ListAccountMembershipsAsync(string accountId, int? page, HttpContext http,
        IPlatformStaffAccountDirectory accounts, OrgDbContext database, IDisclosureAudit audit, TimeProvider clock,
        CancellationToken token)
    {
        if (page is < 1 or > int.MaxValue / PageSize)
        {
            return ApiProblem.InvalidFields(new Dictionary<string, string[]> { ["page"] = ["Invalid page number."] });
        }
        if (!Guid.TryParse(accountId, out Guid id) || id == Guid.Empty)
        {
            return Unavailable();
        }

        PlatformStaffAccount? account = await accounts.FindAsync(id, token);
        if (account is null)
        {
            return Unavailable();
        }

        int pageNumber = page ?? 1;
        List<PlatformAccountMembership> items = await AccountMembershipPage(database, id, pageNumber).ToListAsync(token);
        bool more = items.Count > PageSize;
        if (more)
        {
            items.RemoveAt(PageSize);
        }
        if (items.Count > 0)
        {
            // The membership IDs came from the requested account, so the batch can cover all of its organizations.
            ILookup<Guid, string> roles = await MemberEndpoints.RolesOfAsync(database, organizationId: null,
                [.. items.Select(x => x.MembershipId)], clock.GetUtcNow(), token);
            items = [.. items.Select(x => x with
            {
                Roles = [.. roles[x.MembershipId].Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)],
            })];
        }

        await audit.RecordDisclosureAsync(
            new AuditEffect("PlatformAccount.ListMemberships", Actor(http), null, null, "Account", id)
                { AuditKind = "SensitiveAccess" }, token);
        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new { account, items, nextPage = more ? pageNumber + 1 : (int?)null });
    }

    internal static IQueryable<PlatformAccountMembership> AccountMembershipPage(OrgDbContext database, Guid accountId, int page) =>
        (from membership in database.Memberships.AsNoTracking()
         where membership.AccountId == accountId
         join organization in database.Organizations on membership.OrganizationId equals organization.OrganizationId
         orderby membership.EffectiveFrom, membership.MembershipId
         select new PlatformAccountMembership(membership.MembershipId, organization.OrganizationId,
             organization.OrganizationType, organization.DisplayName, membership.MembershipState,
             membership.EffectiveFrom, membership.EffectiveUntil))
        .Skip((page - 1) * PageSize).Take(PageSize + 1);
}

internal sealed record PlatformAccountMembership(Guid MembershipId, Guid OrganizationId, string OrganizationType,
    string OrganizationName, string State, DateTimeOffset? EffectiveFrom, DateTimeOffset? EffectiveUntil)
{
    public IReadOnlyList<string> Roles { get; init; } = [];
}
