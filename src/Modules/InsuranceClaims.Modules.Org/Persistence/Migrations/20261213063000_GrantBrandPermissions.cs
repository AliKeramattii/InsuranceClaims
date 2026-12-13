using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace InsuranceClaims.Modules.Org.Persistence.Migrations;

[DbContext(typeof(OrgDbContext))]
[Migration("20261213063000_GrantBrandPermissions")]
internal sealed class GrantBrandPermissions : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(
        """
        INSERT INTO dbo.Org_Permission
            (PermissionId, OrganizationId, OperationCode, PermittedResourceKind, PermissionPolicyVersion, DelegationEligible)
        SELECT NEWID(), brokerage.OrganizationId, wanted.[OperationCode], 'Brand', 1, 0
        FROM dbo.Org_BrokerageTenant AS brokerage
        CROSS JOIN (VALUES ('Brand.Read'), ('Brand.Manage'), ('Brand.Publish')) AS wanted ([OperationCode]);

        INSERT INTO dbo.Org_RolePermission
            (RolePermissionId, OrganizationId, RoleId, PermissionId, RoleVersion, EffectiveUntil)
        SELECT NEWID(), role.OrganizationId, role.RoleId, permission.PermissionId, role.RolePolicyVersion, NULL
        FROM dbo.Org_OrganizationRole AS role
        JOIN dbo.Org_Permission AS permission ON permission.OrganizationId = role.OrganizationId
        WHERE role.RoleTypeCode = 'BrokerageAdmin' AND role.RoleState = 'Active'
            AND permission.OperationCode IN ('Brand.Read', 'Brand.Manage', 'Brand.Publish')
            AND permission.PermittedResourceKind = 'Brand' AND permission.PermissionPolicyVersion = 1;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(
        """
        DELETE link FROM dbo.Org_RolePermission AS link
        JOIN dbo.Org_Permission AS permission ON permission.PermissionId = link.PermissionId
        WHERE permission.OperationCode IN ('Brand.Read', 'Brand.Manage', 'Brand.Publish')
            AND permission.PermittedResourceKind = 'Brand';

        DELETE FROM dbo.Org_Permission WHERE OperationCode IN ('Brand.Read', 'Brand.Manage', 'Brand.Publish')
            AND PermittedResourceKind = 'Brand';
        """);
}
