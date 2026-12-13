using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace InsuranceClaims.Modules.Org.Persistence.Migrations;

[DbContext(typeof(OrgDbContext))]
[Migration("20261213061000_GrantClaimDraftPermissions")]
internal sealed class GrantClaimDraftPermissions : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(
        """
        INSERT INTO dbo.Org_Permission
            (PermissionId, OrganizationId, OperationCode, PermittedResourceKind, PermissionPolicyVersion, DelegationEligible)
        SELECT NEWID(), held.OrganizationId, wanted.OperationCode, 'ClaimRequest', held.PermissionPolicyVersion, 0
        FROM dbo.Org_Permission AS held
        CROSS JOIN (VALUES ('ClaimDraft.Read'), ('ClaimDraft.Manage')) AS wanted (OperationCode)
        WHERE held.OperationCode = 'Case.UpdateDraft' AND held.PermittedResourceKind = 'Case';

        INSERT INTO dbo.Org_RolePermission
            (RolePermissionId, OrganizationId, RoleId, PermissionId, RoleVersion, EffectiveUntil)
        SELECT NEWID(), link.OrganizationId, link.RoleId, added.PermissionId, link.RoleVersion, link.EffectiveUntil
        FROM dbo.Org_RolePermission AS link
        JOIN dbo.Org_OrganizationRole AS role ON role.RoleId = link.RoleId AND role.OrganizationId = link.OrganizationId
        JOIN dbo.Org_Permission AS held ON held.PermissionId = link.PermissionId AND held.OrganizationId = link.OrganizationId
        JOIN dbo.Org_Permission AS added ON added.OrganizationId = held.OrganizationId
            AND added.PermissionPolicyVersion = held.PermissionPolicyVersion
        WHERE role.RoleTypeCode = 'Broker'
            AND held.OperationCode = 'Case.UpdateDraft' AND held.PermittedResourceKind = 'Case'
            AND added.OperationCode IN ('ClaimDraft.Read', 'ClaimDraft.Manage') AND added.PermittedResourceKind = 'ClaimRequest';
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(
        """
        DELETE link FROM dbo.Org_RolePermission AS link
        JOIN dbo.Org_Permission AS permission ON permission.PermissionId = link.PermissionId
        WHERE permission.OperationCode IN ('ClaimDraft.Read', 'ClaimDraft.Manage')
            AND permission.PermittedResourceKind = 'ClaimRequest';

        DELETE FROM dbo.Org_Permission WHERE OperationCode IN ('ClaimDraft.Read', 'ClaimDraft.Manage')
            AND PermittedResourceKind = 'ClaimRequest';
        """);
}
