using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Org.Persistence.Migrations
{
    /// <summary>
    /// Data only: the assessment operations for the roles that existed before them. A broker or operator
    /// role gains its operations only if it may already change a draft case; every active assessor role
    /// gains the assessor's. The grant writes no audit record.
    /// </summary>
    [DbContext(typeof(OrgDbContext))]
    [Migration("20261213050000_GrantAssessmentPermissions")]
    internal sealed class GrantAssessmentPermissions : Migration
    {
        private const string Wanted =
            """
            (VALUES
                ('Broker', 'AssessmentOffer.Manage', 'AssessmentOffer'),
                ('Broker', 'Assessment.Read', 'Assignment'),
                ('Broker', 'Assignment.Revoke', 'Assignment'),
                ('Broker', 'Report.Review', 'Assignment'),
                ('Operator', 'AssessmentOffer.Manage', 'AssessmentOffer'),
                ('Operator', 'Assessment.Read', 'Assignment'),
                ('Assessor', 'AssessmentOffer.Respond', 'AssessmentOffer'),
                ('Assessor', 'Assignment.Work', 'Assignment'))
                AS wanted (RoleType, OperationCode, ResourceKind)
            """;

        private const string Codes =
            "('AssessmentOffer.Manage', 'Assessment.Read', 'Assignment.Revoke', 'Report.Review', "
            + "'AssessmentOffer.Respond', 'Assignment.Work')";

        /// <summary>The roles that are to gain something. An assessor role held nothing until now.</summary>
        private const string Eligible =
            """
            role.RoleState = 'Active' AND (role.RoleTypeCode = 'Assessor' OR EXISTS (
                SELECT 1 FROM dbo.Org_RolePermission AS link
                JOIN dbo.Org_Permission AS held
                    ON held.PermissionId = link.PermissionId AND held.OrganizationId = link.OrganizationId
                WHERE link.RoleId = role.RoleId AND link.RoleVersion = role.RolePolicyVersion
                    AND link.EffectiveUntil IS NULL
                    AND held.OperationCode = 'Case.UpdateDraft' AND held.PermittedResourceKind = 'Case'))
            """;

        /// <summary>Safe to run again: it adds only what is missing.</summary>
        internal const string GrantSql =
            $"""
            INSERT INTO dbo.Org_Permission
                (PermissionId, OrganizationId, OperationCode, PermittedResourceKind, PermissionPolicyVersion,
                DelegationEligible)
            SELECT NEWID(), missing.OrganizationId, missing.OperationCode, missing.ResourceKind,
                missing.RolePolicyVersion, 0
            FROM (
                SELECT DISTINCT role.OrganizationId, wanted.OperationCode, wanted.ResourceKind,
                    role.RolePolicyVersion
                FROM dbo.Org_OrganizationRole AS role
                JOIN {Wanted} ON wanted.RoleType = role.RoleTypeCode
                WHERE {Eligible}) AS missing
            WHERE NOT EXISTS (SELECT 1 FROM dbo.Org_Permission AS present
                WHERE present.OrganizationId = missing.OrganizationId
                    AND present.OperationCode = missing.OperationCode
                    AND present.PermittedResourceKind = missing.ResourceKind
                    AND present.PermissionPolicyVersion = missing.RolePolicyVersion);

            INSERT INTO dbo.Org_RolePermission
                (RolePermissionId, OrganizationId, RoleId, PermissionId, RoleVersion, EffectiveUntil)
            SELECT NEWID(), role.OrganizationId, role.RoleId, added.PermissionId, role.RolePolicyVersion, NULL
            FROM dbo.Org_OrganizationRole AS role
            JOIN {Wanted} ON wanted.RoleType = role.RoleTypeCode
            JOIN dbo.Org_Permission AS added
                ON added.OrganizationId = role.OrganizationId AND added.OperationCode = wanted.OperationCode
                    AND added.PermittedResourceKind = wanted.ResourceKind
                    AND added.PermissionPolicyVersion = role.RolePolicyVersion
            WHERE {Eligible}
                AND NOT EXISTS (SELECT 1 FROM dbo.Org_RolePermission AS present
                    WHERE present.RoleId = role.RoleId AND present.PermissionId = added.PermissionId
                        AND present.RoleVersion = role.RolePolicyVersion);
            """;

        protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(GrantSql);

        protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(
            $"""
            DELETE link FROM dbo.Org_RolePermission AS link
            JOIN dbo.Org_Permission AS permission ON permission.PermissionId = link.PermissionId
            WHERE permission.OperationCode IN {Codes};

            DELETE FROM dbo.Org_Permission WHERE OperationCode IN {Codes};
            """);
    }
}
