using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace InsuranceClaims.Modules.Org.Persistence.Migrations
{
    /// <summary>
    /// Data only: every role that may change a draft case also gets Case.UpdateDetails, so that
    /// Broker and Operator grants made before that operation existed keep working. No role gains
    /// anything unless it already held Case.UpdateDraft. The model does not change.
    /// </summary>
    [DbContext(typeof(OrgDbContext))]
    [Migration("20261213030000_GrantCaseUpdateDetails")]
    internal sealed class GrantCaseUpdateDetails : Migration
    {
        /// <summary>Safe to run again: it adds only what is missing.</summary>
        internal const string GrantSql =
            """
            INSERT INTO dbo.Org_Permission
                (PermissionId, OrganizationId, OperationCode, PermittedResourceKind, PermissionPolicyVersion,
                DelegationEligible)
            SELECT NEWID(), held.OrganizationId, 'Case.UpdateDetails', held.PermittedResourceKind,
                held.PermissionPolicyVersion, 0
            FROM dbo.Org_Permission AS held
            WHERE held.OperationCode = 'Case.UpdateDraft' AND held.PermittedResourceKind = 'Case'
                AND NOT EXISTS (SELECT 1 FROM dbo.Org_Permission AS added
                    WHERE added.OrganizationId = held.OrganizationId AND added.OperationCode = 'Case.UpdateDetails'
                        AND added.PermittedResourceKind = held.PermittedResourceKind
                        AND added.PermissionPolicyVersion = held.PermissionPolicyVersion);

            INSERT INTO dbo.Org_RolePermission
                (RolePermissionId, OrganizationId, RoleId, PermissionId, RoleVersion, EffectiveUntil)
            SELECT NEWID(), link.OrganizationId, link.RoleId, added.PermissionId, link.RoleVersion, link.EffectiveUntil
            FROM dbo.Org_RolePermission AS link
            JOIN dbo.Org_Permission AS held
                ON held.PermissionId = link.PermissionId AND held.OrganizationId = link.OrganizationId
            JOIN dbo.Org_Permission AS added
                ON added.OrganizationId = held.OrganizationId AND added.OperationCode = 'Case.UpdateDetails'
                    AND added.PermittedResourceKind = held.PermittedResourceKind
                    AND added.PermissionPolicyVersion = held.PermissionPolicyVersion
            WHERE held.OperationCode = 'Case.UpdateDraft' AND held.PermittedResourceKind = 'Case'
                AND NOT EXISTS (SELECT 1 FROM dbo.Org_RolePermission AS present
                    WHERE present.RoleId = link.RoleId AND present.PermissionId = added.PermissionId
                        AND present.RoleVersion = link.RoleVersion);
            """;

        protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(GrantSql);

        protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(
            """
            DELETE link FROM dbo.Org_RolePermission AS link
            JOIN dbo.Org_Permission AS permission ON permission.PermissionId = link.PermissionId
            WHERE permission.OperationCode = 'Case.UpdateDetails';

            DELETE FROM dbo.Org_Permission WHERE OperationCode = 'Case.UpdateDetails';
            """);
    }
}
