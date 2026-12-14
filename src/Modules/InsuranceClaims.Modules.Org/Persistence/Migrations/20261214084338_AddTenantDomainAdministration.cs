using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Org.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class AddTenantDomainAdministration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "DomainId",
                schema: "dbo",
                table: "Org_TenantDomain",
                type: "uniqueidentifier",
                nullable: false,
                defaultValueSql: "NEWID()");

            migrationBuilder.AddColumn<byte[]>(
                name: "RowVersion",
                schema: "dbo",
                table: "Org_TenantDomain",
                type: "rowversion",
                rowVersion: true,
                nullable: false);

            migrationBuilder.CreateIndex(
                name: "IX_Org_TenantDomain_DomainId",
                schema: "dbo",
                table: "Org_TenantDomain",
                column: "DomainId",
                unique: true);

            migrationBuilder.Sql("""
                INSERT INTO dbo.Org_Permission
                    (PermissionId, OrganizationId, OperationCode, PermittedResourceKind, PermissionPolicyVersion, DelegationEligible)
                SELECT NEWID(), brokerage.OrganizationId, wanted.OperationCode, 'TenantDomain', 1, 0
                FROM dbo.Org_BrokerageTenant AS brokerage
                CROSS JOIN (VALUES ('TenantDomain.Read'), ('TenantDomain.Manage')) AS wanted (OperationCode);

                INSERT INTO dbo.Org_RolePermission
                    (RolePermissionId, OrganizationId, RoleId, PermissionId, RoleVersion, EffectiveUntil)
                SELECT NEWID(), role.OrganizationId, role.RoleId, permission.PermissionId, role.RolePolicyVersion, NULL
                FROM dbo.Org_OrganizationRole AS role
                JOIN dbo.Org_Permission AS permission ON permission.OrganizationId = role.OrganizationId
                WHERE role.RoleTypeCode = 'BrokerageAdmin' AND role.RoleState = 'Active'
                    AND permission.OperationCode IN ('TenantDomain.Read', 'TenantDomain.Manage')
                    AND permission.PermittedResourceKind = 'TenantDomain' AND permission.PermissionPolicyVersion = 1;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DELETE link FROM dbo.Org_RolePermission AS link
                JOIN dbo.Org_Permission AS permission ON permission.PermissionId = link.PermissionId
                WHERE permission.OperationCode IN ('TenantDomain.Read', 'TenantDomain.Manage')
                    AND permission.PermittedResourceKind = 'TenantDomain';

                DELETE FROM dbo.Org_Permission WHERE OperationCode IN ('TenantDomain.Read', 'TenantDomain.Manage')
                    AND PermittedResourceKind = 'TenantDomain';
                """);

            migrationBuilder.DropIndex(
                name: "IX_Org_TenantDomain_DomainId",
                schema: "dbo",
                table: "Org_TenantDomain");

            migrationBuilder.DropColumn(
                name: "DomainId",
                schema: "dbo",
                table: "Org_TenantDomain");

            migrationBuilder.DropColumn(
                name: "RowVersion",
                schema: "dbo",
                table: "Org_TenantDomain");
        }
    }
}
