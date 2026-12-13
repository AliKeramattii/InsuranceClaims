using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace InsuranceClaims.Modules.Org.Persistence.Migrations
{
    /// <summary>
    /// Data only: the review, duplicate and document request operations for the Broker and Operator
    /// roles that existed before them. Only a role that may already change a draft case gains anything,
    /// and each role type gets only its own operations. The grant writes no audit record.
    /// </summary>
    [DbContext(typeof(OrgDbContext))]
    [Migration("20261213040000_GrantCaseReviewPermissions")]
    internal sealed class GrantCaseReviewPermissions : Migration
    {
        private const string Wanted =
            """
            (VALUES
                ('Broker', 'Case.ResolveDuplicate', 'Case'),
                ('Broker', 'DocumentRequest.Read', 'DocumentRequest'),
                ('Broker', 'DocumentRequest.Manage', 'DocumentRequest'),
                ('Operator', 'Case.ConfirmReview', 'Case'),
                ('Operator', 'DocumentRequest.Read', 'DocumentRequest'),
                ('Operator', 'DocumentRequest.Manage', 'DocumentRequest'))
                AS wanted (RoleType, OperationCode, ResourceKind)
            """;

        /// <summary>The links of the roles, to find those that may change a draft case.</summary>
        private const string Holders =
            """
            FROM dbo.Org_RolePermission AS link
            JOIN dbo.Org_Permission AS held
                ON held.PermissionId = link.PermissionId AND held.OrganizationId = link.OrganizationId
            JOIN dbo.Org_OrganizationRole AS role
                ON role.RoleId = link.RoleId AND role.OrganizationId = link.OrganizationId
            """;

        private const string HoldsUpdateDraft =
            "held.OperationCode = 'Case.UpdateDraft' AND held.PermittedResourceKind = 'Case'";

        /// <summary>Safe to run again: it adds only what is missing.</summary>
        internal const string GrantSql =
            $"""
            INSERT INTO dbo.Org_Permission
                (PermissionId, OrganizationId, OperationCode, PermittedResourceKind, PermissionPolicyVersion,
                DelegationEligible)
            SELECT NEWID(), missing.OrganizationId, missing.OperationCode, missing.ResourceKind,
                missing.PermissionPolicyVersion, 0
            FROM (
                SELECT DISTINCT link.OrganizationId, wanted.OperationCode, wanted.ResourceKind,
                    held.PermissionPolicyVersion
                {Holders}
                JOIN {Wanted} ON wanted.RoleType = role.RoleTypeCode
                WHERE {HoldsUpdateDraft}) AS missing
            WHERE NOT EXISTS (SELECT 1 FROM dbo.Org_Permission AS present
                WHERE present.OrganizationId = missing.OrganizationId
                    AND present.OperationCode = missing.OperationCode
                    AND present.PermittedResourceKind = missing.ResourceKind
                    AND present.PermissionPolicyVersion = missing.PermissionPolicyVersion);

            INSERT INTO dbo.Org_RolePermission
                (RolePermissionId, OrganizationId, RoleId, PermissionId, RoleVersion, EffectiveUntil)
            SELECT NEWID(), link.OrganizationId, link.RoleId, added.PermissionId, link.RoleVersion, link.EffectiveUntil
            {Holders}
            JOIN {Wanted} ON wanted.RoleType = role.RoleTypeCode
            JOIN dbo.Org_Permission AS added
                ON added.OrganizationId = link.OrganizationId AND added.OperationCode = wanted.OperationCode
                    AND added.PermittedResourceKind = wanted.ResourceKind
                    AND added.PermissionPolicyVersion = held.PermissionPolicyVersion
            WHERE {HoldsUpdateDraft}
                AND NOT EXISTS (SELECT 1 FROM dbo.Org_RolePermission AS present
                    WHERE present.RoleId = link.RoleId AND present.PermissionId = added.PermissionId
                        AND present.RoleVersion = link.RoleVersion);
            """;

        protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(GrantSql);

        protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(
            """
            DELETE link FROM dbo.Org_RolePermission AS link
            JOIN dbo.Org_Permission AS permission ON permission.PermissionId = link.PermissionId
            WHERE permission.OperationCode IN
                ('Case.ConfirmReview', 'Case.ResolveDuplicate', 'DocumentRequest.Read', 'DocumentRequest.Manage');

            DELETE FROM dbo.Org_Permission WHERE OperationCode IN
                ('Case.ConfirmReview', 'Case.ResolveDuplicate', 'DocumentRequest.Read', 'DocumentRequest.Manage');
            """);
    }
}
