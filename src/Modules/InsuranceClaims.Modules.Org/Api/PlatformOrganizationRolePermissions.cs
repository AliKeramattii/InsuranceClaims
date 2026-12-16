using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Org.Api;

internal static partial class PlatformOrganizationEndpoints
{
    private static async Task<IResult> ListRolePermissionsAsync(string organizationId, string roleId, int? page,
        HttpContext http, OrgDbContext database, IDisclosureAudit audit, CancellationToken token)
    {
        if (page is < 1 or > int.MaxValue / PageSize)
        {
            return ApiProblem.InvalidFields(new Dictionary<string, string[]> { ["page"] = ["Invalid page number."] });
        }
        if (!Guid.TryParse(organizationId, out Guid organization) || organization == Guid.Empty
            || !Guid.TryParse(roleId, out Guid role) || role == Guid.Empty)
        {
            return Unavailable();
        }

        var scope = await (
            from definition in database.OrganizationRoles.AsNoTracking()
            where definition.OrganizationId == organization && definition.RoleId == role
            join tenant in database.BrokerageTenants on definition.OrganizationId equals tenant.OrganizationId into tenants
            from tenant in tenants.DefaultIfEmpty()
            select new { definition.RoleTypeCode, definition.RoleState, definition.RolePolicyVersion, TenantId = (Guid?)tenant.TenantId })
            .SingleOrDefaultAsync(token);
        if (scope is null)
        {
            return Unavailable();
        }

        int pageNumber = page ?? 1;
        List<PlatformRolePermission> items = await RolePermissionPage(database, organization, role, scope.RolePolicyVersion, pageNumber)
            .ToListAsync(token);
        bool more = items.Count > PageSize;
        if (more)
        {
            items.RemoveAt(PageSize);
        }

        await audit.RecordDisclosureAsync(
            new AuditEffect("PlatformOrganization.ReadRolePermissions", Actor(http), scope.TenantId, null,
                "OrganizationRole", role) { AuditKind = "SensitiveAccess" }, token);
        http.Response.Headers.CacheControl = "no-store";
        return Results.Ok(new
        {
            organizationId = organization,
            roleId = role,
            scope.RoleTypeCode,
            scope.RoleState,
            scope.RolePolicyVersion,
            items,
            nextPage = more ? pageNumber + 1 : (int?)null,
        });
    }

    internal static IQueryable<PlatformRolePermission> RolePermissionPage(
        OrgDbContext database, Guid organizationId, Guid roleId, int rolePolicyVersion, int page) =>
        (from link in database.RolePermissions.AsNoTracking()
         where link.OrganizationId == organizationId && link.RoleId == roleId && link.RoleVersion == rolePolicyVersion
         join permission in database.Permissions on new { link.OrganizationId, link.PermissionId }
             equals new { permission.OrganizationId, permission.PermissionId }
         orderby permission.OperationCode, permission.PermittedResourceKind, permission.PermissionPolicyVersion, permission.PermissionId
         select new PlatformRolePermission(permission.PermissionId, permission.OperationCode, permission.PermittedResourceKind,
             permission.PermissionPolicyVersion, permission.DelegationEligible, link.EffectiveUntil))
        .Skip((page - 1) * PageSize).Take(PageSize + 1);
}

internal sealed record PlatformRolePermission(Guid PermissionId, string OperationCode, string PermittedResourceKind,
    int PermissionPolicyVersion, bool DelegationEligible, DateTimeOffset? EffectiveUntil);
