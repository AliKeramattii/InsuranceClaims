using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace InsuranceClaims.Modules.Org.Persistence.Migrations;

/// <summary>Grants the pre-review correction operation to roles already allowed to edit open case details.</summary>
[DbContext(typeof(OrgDbContext))]
[Migration("20261213063500_GrantCaseCorrectionPermission")]
internal sealed class GrantCaseCorrectionPermission : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(
        """
        INSERT INTO dbo.Org_Permission
            (PermissionId, OrganizationId, OperationCode, PermittedResourceKind, PermissionPolicyVersion, DelegationEligible)
        SELECT NEWID(), held.OrganizationId, 'Case.CorrectRegistration', 'Case', held.PermissionPolicyVersion, 0
        FROM dbo.Org_Permission AS held
        WHERE held.OperationCode = 'Case.UpdateDetails' AND held.PermittedResourceKind = 'Case'
            AND NOT EXISTS (SELECT 1 FROM dbo.Org_Permission AS present
                WHERE present.OrganizationId = held.OrganizationId
                    AND present.OperationCode = 'Case.CorrectRegistration' AND present.PermittedResourceKind = 'Case'
                    AND present.PermissionPolicyVersion = held.PermissionPolicyVersion);

        INSERT INTO dbo.Org_RolePermission
            (RolePermissionId, OrganizationId, RoleId, PermissionId, RoleVersion, EffectiveUntil)
        SELECT NEWID(), link.OrganizationId, link.RoleId, added.PermissionId, link.RoleVersion, link.EffectiveUntil
        FROM dbo.Org_RolePermission AS link
        JOIN dbo.Org_OrganizationRole AS role ON role.RoleId = link.RoleId AND role.OrganizationId = link.OrganizationId
        JOIN dbo.Org_Permission AS held ON held.PermissionId = link.PermissionId AND held.OrganizationId = link.OrganizationId
        JOIN dbo.Org_Permission AS added ON added.OrganizationId = held.OrganizationId
            AND added.PermissionPolicyVersion = held.PermissionPolicyVersion
        WHERE role.RoleTypeCode IN ('Broker', 'Operator')
            AND held.OperationCode = 'Case.UpdateDetails' AND held.PermittedResourceKind = 'Case'
            AND added.OperationCode = 'Case.CorrectRegistration' AND added.PermittedResourceKind = 'Case'
            AND NOT EXISTS (SELECT 1 FROM dbo.Org_RolePermission AS present
                WHERE present.RoleId = link.RoleId AND present.PermissionId = added.PermissionId
                    AND present.RoleVersion = link.RoleVersion);
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(
        """
        DELETE link FROM dbo.Org_RolePermission AS link
        JOIN dbo.Org_Permission AS permission ON permission.PermissionId = link.PermissionId
        WHERE permission.OperationCode = 'Case.CorrectRegistration' AND permission.PermittedResourceKind = 'Case';

        DELETE FROM dbo.Org_Permission
        WHERE OperationCode = 'Case.CorrectRegistration' AND PermittedResourceKind = 'Case';
        """);
}
