using System.Data;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Modules.Org.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace InsuranceClaims.Modules.Org.Api;

internal static partial class PlatformOrganizationEndpoints
{
    private static async Task<IResult> ListMembershipRoleGrantsAsync(string organizationId, string membershipId, int? page,
        HttpContext http, OrgDbContext database, IMembershipRoleGrantAudit history, IDisclosureAudit audit, CancellationToken token)
    {
        if (page is < 1 or > int.MaxValue / PageSize)
        {
            return ApiProblem.InvalidFields(new Dictionary<string, string[]> { ["page"] = ["Invalid page number."] });
        }
        if (!Guid.TryParse(organizationId, out Guid organization) || organization == Guid.Empty
            || !Guid.TryParse(membershipId, out Guid membership) || membership == Guid.Empty)
        {
            return Unavailable();
        }

        await using var transaction = await database.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        var scope = await (
            from member in database.Memberships.AsNoTracking()
            where member.OrganizationId == organization && member.MembershipId == membership
            join detail in Details(database) on member.OrganizationId equals detail.OrganizationId
            select new { detail.TenantId }).SingleOrDefaultAsync(token);
        if (scope is null)
        {
            return Unavailable();
        }

        int pageNumber = page ?? 1;
        List<PlatformMembershipRoleGrant> items = await MembershipRoleGrantPage(database, organization, membership, pageNumber)
            .ToListAsync(token);
        bool more = items.Count > PageSize;
        if (more)
        {
            items.RemoveAt(PageSize);
        }

        if (items.Count > 0)
        {
            var evidence = await history.ReadAsync(transaction.GetDbTransaction(), organization, scope.TenantId,
                [.. items.Select(x => x.RoleGrantId)], token);
            for (int index = 0; index < items.Count; index++)
            {
                PlatformMembershipRoleGrant grant = items[index];
                if (evidence.TryGetValue(grant.RoleGrantId, out RoleGrantEvidence? recorded))
                {
                    items[index] = grant with { GrantEvidence = recorded.Grant, RevocationEvidence = recorded.Revocation };
                }
            }
        }
        await transaction.CommitAsync(token);

        await audit.RecordDisclosureAsync(
            new AuditEffect("PlatformOrganization.ListMembershipRoleGrants", Actor(http), scope.TenantId, null,
                "Membership", membership) { AuditKind = "SensitiveAccess" }, token);
        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new { items, nextPage = more ? pageNumber + 1 : (int?)null });
    }

    internal static IQueryable<PlatformMembershipRoleGrant> MembershipRoleGrantPage(
        OrgDbContext database, Guid organizationId, Guid membershipId, int page) =>
        (from grant in database.MembershipRoleGrants.AsNoTracking()
         where grant.OrganizationId == organizationId && grant.MembershipId == membershipId
         join role in database.OrganizationRoles on new { grant.OrganizationId, grant.RoleId }
             equals new { role.OrganizationId, role.RoleId }
         orderby grant.EffectiveFrom descending, grant.RoleGrantId descending
         select new PlatformMembershipRoleGrant(grant.MembershipId, grant.RoleGrantId, grant.RoleId, role.RoleTypeCode,
             grant.GrantState, grant.EffectiveFrom, grant.EffectiveUntil))
        .Skip((page - 1) * PageSize).Take(PageSize + 1);
}

internal sealed record PlatformMembershipRoleGrant(Guid MembershipId, Guid RoleGrantId, Guid RoleId, string RoleTypeCode,
    string GrantState, DateTimeOffset? EffectiveFrom, DateTimeOffset? EffectiveUntil)
{
    public RoleGrantAuditEvent? GrantEvidence { get; init; }
    public RoleGrantAuditEvent? RevocationEvidence { get; init; }
}
