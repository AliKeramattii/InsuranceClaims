using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace InsuranceClaims.Modules.Org.Persistence.Migrations;

[DbContext(typeof(OrgDbContext))]
[Migration("20261213064000_GrantDirectReassessmentPermission")]
internal sealed class GrantDirectReassessmentPermission : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(
        """
        INSERT INTO dbo.Org_Permission
            (PermissionId, OrganizationId, OperationCode, PermittedResourceKind, PermissionPolicyVersion, DelegationEligible)
        SELECT NEWID(), held.OrganizationId, 'Assignment.Reassess', 'Assignment', held.PermissionPolicyVersion, 0
        FROM dbo.Org_Permission AS held
        WHERE held.OperationCode = 'AssessmentOffer.Reassess' AND held.PermittedResourceKind = 'AssessmentOffer';

        INSERT INTO dbo.Org_RolePermission
            (RolePermissionId, OrganizationId, RoleId, PermissionId, RoleVersion, EffectiveUntil)
        SELECT NEWID(), link.OrganizationId, link.RoleId, added.PermissionId, link.RoleVersion, link.EffectiveUntil
        FROM dbo.Org_RolePermission AS link
        JOIN dbo.Org_OrganizationRole AS role ON role.RoleId = link.RoleId AND role.OrganizationId = link.OrganizationId
        JOIN dbo.Org_Permission AS held ON held.PermissionId = link.PermissionId AND held.OrganizationId = link.OrganizationId
        JOIN dbo.Org_Permission AS added ON added.OrganizationId = held.OrganizationId
            AND added.PermissionPolicyVersion = held.PermissionPolicyVersion
        WHERE role.RoleTypeCode = 'Broker'
            AND held.OperationCode = 'AssessmentOffer.Reassess' AND held.PermittedResourceKind = 'AssessmentOffer'
            AND added.OperationCode = 'Assignment.Reassess' AND added.PermittedResourceKind = 'Assignment';
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(
        """
        DELETE link FROM dbo.Org_RolePermission AS link
        JOIN dbo.Org_Permission AS permission ON permission.PermissionId = link.PermissionId
        WHERE permission.OperationCode = 'Assignment.Reassess' AND permission.PermittedResourceKind = 'Assignment';

        DELETE FROM dbo.Org_Permission
        WHERE OperationCode = 'Assignment.Reassess' AND PermittedResourceKind = 'Assignment';
        """);
}
