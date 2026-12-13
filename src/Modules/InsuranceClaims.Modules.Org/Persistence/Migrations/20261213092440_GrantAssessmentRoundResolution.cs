using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace InsuranceClaims.Modules.Org.Persistence.Migrations;

[DbContext(typeof(OrgDbContext))]
[Migration("20261213092440_GrantAssessmentRoundResolution")]
internal sealed class GrantAssessmentRoundResolution : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(
        """
        INSERT INTO dbo.Org_Permission
            (PermissionId, OrganizationId, OperationCode, PermittedResourceKind, PermissionPolicyVersion, DelegationEligible)
        SELECT NEWID(), held.OrganizationId, 'Assessment.Resolve', 'AssessmentOffer', held.PermissionPolicyVersion, 0
        FROM dbo.Org_Permission AS held
        WHERE held.OperationCode = 'Assignment.Revoke' AND held.PermittedResourceKind = 'Assignment'
            AND NOT EXISTS (SELECT 1 FROM dbo.Org_Permission AS present
                WHERE present.OrganizationId = held.OrganizationId
                    AND present.OperationCode = 'Assessment.Resolve' AND present.PermittedResourceKind = 'AssessmentOffer'
                    AND present.PermissionPolicyVersion = held.PermissionPolicyVersion);

        INSERT INTO dbo.Org_RolePermission
            (RolePermissionId, OrganizationId, RoleId, PermissionId, RoleVersion, EffectiveUntil)
        SELECT NEWID(), link.OrganizationId, link.RoleId, added.PermissionId, link.RoleVersion, link.EffectiveUntil
        FROM dbo.Org_RolePermission AS link
        JOIN dbo.Org_OrganizationRole AS role ON role.RoleId = link.RoleId AND role.OrganizationId = link.OrganizationId
        JOIN dbo.Org_Permission AS held ON held.PermissionId = link.PermissionId AND held.OrganizationId = link.OrganizationId
        JOIN dbo.Org_Permission AS added ON added.OrganizationId = held.OrganizationId
            AND added.PermissionPolicyVersion = held.PermissionPolicyVersion
        WHERE role.RoleTypeCode = 'Broker'
            AND held.OperationCode = 'Assignment.Revoke' AND held.PermittedResourceKind = 'Assignment'
            AND added.OperationCode = 'Assessment.Resolve' AND added.PermittedResourceKind = 'AssessmentOffer'
            AND NOT EXISTS (SELECT 1 FROM dbo.Org_RolePermission AS present
                WHERE present.RoleId = link.RoleId AND present.PermissionId = added.PermissionId
                    AND present.RoleVersion = link.RoleVersion);
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(
        """
        DELETE link FROM dbo.Org_RolePermission AS link
        JOIN dbo.Org_Permission AS permission ON permission.PermissionId = link.PermissionId
        WHERE permission.OperationCode = 'Assessment.Resolve' AND permission.PermittedResourceKind = 'AssessmentOffer';

        DELETE FROM dbo.Org_Permission
        WHERE OperationCode = 'Assessment.Resolve' AND PermittedResourceKind = 'AssessmentOffer';
        """);
}
