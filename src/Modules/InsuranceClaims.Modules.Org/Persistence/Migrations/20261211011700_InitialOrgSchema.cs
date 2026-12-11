using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Org.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class InitialOrgSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "dbo");

            migrationBuilder.CreateTable(
                name: "Org_Organization",
                schema: "dbo",
                columns: table => new
                {
                    OrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrganizationType = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    DisplayName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    AccessState = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    SuspensionKind = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: true),
                    StateEffectiveAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Org_Organization", x => x.OrganizationId);
                    table.UniqueConstraint("AK_Org_Organization_OrganizationId_OrganizationType", x => new { x.OrganizationId, x.OrganizationType });
                    table.CheckConstraint("CK_Org_Organization_State", "[AccessState] IN ('Active','Suspended','Inactive')");
                    table.CheckConstraint("CK_Org_Organization_StateEffectiveAt_Utc", "DATEPART(tzoffset, [StateEffectiveAt]) = 0");
                    table.CheckConstraint("CK_Org_Organization_Suspension", "([AccessState] = 'Suspended' AND [SuspensionKind] IS NOT NULL AND [SuspensionKind] IN ('Commercial','Security')) OR ([AccessState] <> 'Suspended' AND [SuspensionKind] IS NULL)");
                    table.CheckConstraint("CK_Org_Organization_Type", "[OrganizationType] IN ('Brokerage','InsuranceCompany')");
                });

            migrationBuilder.CreateTable(
                name: "Org_BrokerageTenant",
                schema: "dbo",
                columns: table => new
                {
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrganizationType = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    EstablishedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Org_BrokerageTenant", x => x.TenantId);
                    table.CheckConstraint("CK_Org_BrokerageTenant_EstablishedAt_Utc", "DATEPART(tzoffset, [EstablishedAt]) = 0");
                    table.CheckConstraint("CK_Org_BrokerageTenant_Type", "[OrganizationType] = 'Brokerage'");
                    table.ForeignKey(
                        name: "FK_Org_BrokerageTenant_Org_Organization_OrganizationId_OrganizationType",
                        columns: x => new { x.OrganizationId, x.OrganizationType },
                        principalSchema: "dbo",
                        principalTable: "Org_Organization",
                        principalColumns: new[] { "OrganizationId", "OrganizationType" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Org_Membership",
                schema: "dbo",
                columns: table => new
                {
                    MembershipId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MembershipState = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    EffectiveFrom = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    EffectiveUntil = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Org_Membership", x => x.MembershipId);
                    table.UniqueConstraint("AK_Org_Membership_OrganizationId_MembershipId", x => new { x.OrganizationId, x.MembershipId });
                    table.CheckConstraint("CK_Org_Membership_EffectiveFrom_Utc", "DATEPART(tzoffset, [EffectiveFrom]) = 0");
                    table.CheckConstraint("CK_Org_Membership_EffectiveUntil_Utc", "DATEPART(tzoffset, [EffectiveUntil]) = 0");
                    table.CheckConstraint("CK_Org_Membership_State", "[MembershipState] IN ('Active','Suspended','Inactive')");
                    table.ForeignKey(
                        name: "FK_Org_Membership_Org_Organization_OrganizationId",
                        column: x => x.OrganizationId,
                        principalSchema: "dbo",
                        principalTable: "Org_Organization",
                        principalColumn: "OrganizationId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Org_OrganizationRole",
                schema: "dbo",
                columns: table => new
                {
                    RoleId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RoleTypeCode = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    RolePolicyVersion = table.Column<int>(type: "int", nullable: false),
                    RoleState = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Org_OrganizationRole", x => x.RoleId);
                    table.UniqueConstraint("AK_Org_OrganizationRole_OrganizationId_RoleId", x => new { x.OrganizationId, x.RoleId });
                    table.CheckConstraint("CK_Org_OrganizationRole_State", "[RoleState] IN ('Active','Retired')");
                    table.ForeignKey(
                        name: "FK_Org_OrganizationRole_Org_Organization_OrganizationId",
                        column: x => x.OrganizationId,
                        principalSchema: "dbo",
                        principalTable: "Org_Organization",
                        principalColumn: "OrganizationId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Org_Permission",
                schema: "dbo",
                columns: table => new
                {
                    PermissionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OperationCode = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    PermittedResourceKind = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    PermissionPolicyVersion = table.Column<int>(type: "int", nullable: false),
                    DelegationEligible = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Org_Permission", x => x.PermissionId);
                    table.UniqueConstraint("AK_Org_Permission_OrganizationId_PermissionId", x => new { x.OrganizationId, x.PermissionId });
                    table.ForeignKey(
                        name: "FK_Org_Permission_Org_Organization_OrganizationId",
                        column: x => x.OrganizationId,
                        principalSchema: "dbo",
                        principalTable: "Org_Organization",
                        principalColumn: "OrganizationId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Org_MembershipRoleGrant",
                schema: "dbo",
                columns: table => new
                {
                    RoleGrantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MembershipId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RoleId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    GrantState = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    EffectiveFrom = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    EffectiveUntil = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Org_MembershipRoleGrant", x => x.RoleGrantId);
                    table.CheckConstraint("CK_Org_MembershipRoleGrant_EffectiveFrom_Utc", "DATEPART(tzoffset, [EffectiveFrom]) = 0");
                    table.CheckConstraint("CK_Org_MembershipRoleGrant_EffectiveUntil_Utc", "DATEPART(tzoffset, [EffectiveUntil]) = 0");
                    table.CheckConstraint("CK_Org_MembershipRoleGrant_State", "[GrantState] IN ('Active','Suspended','Revoked','Expired')");
                    table.ForeignKey(
                        name: "FK_Org_MembershipRoleGrant_Org_Membership_OrganizationId_MembershipId",
                        columns: x => new { x.OrganizationId, x.MembershipId },
                        principalSchema: "dbo",
                        principalTable: "Org_Membership",
                        principalColumns: new[] { "OrganizationId", "MembershipId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Org_MembershipRoleGrant_Org_OrganizationRole_OrganizationId_RoleId",
                        columns: x => new { x.OrganizationId, x.RoleId },
                        principalSchema: "dbo",
                        principalTable: "Org_OrganizationRole",
                        principalColumns: new[] { "OrganizationId", "RoleId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Org_RolePermission",
                schema: "dbo",
                columns: table => new
                {
                    RolePermissionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RoleId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PermissionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RoleVersion = table.Column<int>(type: "int", nullable: false),
                    EffectiveUntil = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Org_RolePermission", x => x.RolePermissionId);
                    table.CheckConstraint("CK_Org_RolePermission_EffectiveUntil_Utc", "DATEPART(tzoffset, [EffectiveUntil]) = 0");
                    table.ForeignKey(
                        name: "FK_Org_RolePermission_Org_OrganizationRole_OrganizationId_RoleId",
                        columns: x => new { x.OrganizationId, x.RoleId },
                        principalSchema: "dbo",
                        principalTable: "Org_OrganizationRole",
                        principalColumns: new[] { "OrganizationId", "RoleId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Org_RolePermission_Org_Permission_OrganizationId_PermissionId",
                        columns: x => new { x.OrganizationId, x.PermissionId },
                        principalSchema: "dbo",
                        principalTable: "Org_Permission",
                        principalColumns: new[] { "OrganizationId", "PermissionId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Org_BrokerageTenant_OrganizationId",
                schema: "dbo",
                table: "Org_BrokerageTenant",
                column: "OrganizationId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Org_BrokerageTenant_OrganizationId_OrganizationType",
                schema: "dbo",
                table: "Org_BrokerageTenant",
                columns: new[] { "OrganizationId", "OrganizationType" });

            migrationBuilder.CreateIndex(
                name: "IX_Org_Membership_AccountId_OrganizationId",
                schema: "dbo",
                table: "Org_Membership",
                columns: new[] { "AccountId", "OrganizationId" });

            migrationBuilder.CreateIndex(
                name: "IX_Org_MembershipRoleGrant_MembershipId_GrantState",
                schema: "dbo",
                table: "Org_MembershipRoleGrant",
                columns: new[] { "MembershipId", "GrantState" });

            migrationBuilder.CreateIndex(
                name: "IX_Org_MembershipRoleGrant_OrganizationId_MembershipId",
                schema: "dbo",
                table: "Org_MembershipRoleGrant",
                columns: new[] { "OrganizationId", "MembershipId" });

            migrationBuilder.CreateIndex(
                name: "IX_Org_MembershipRoleGrant_OrganizationId_RoleId",
                schema: "dbo",
                table: "Org_MembershipRoleGrant",
                columns: new[] { "OrganizationId", "RoleId" });

            migrationBuilder.CreateIndex(
                name: "IX_Org_Permission_OrganizationId_OperationCode_PermittedResourceKind_PermissionPolicyVersion",
                schema: "dbo",
                table: "Org_Permission",
                columns: new[] { "OrganizationId", "OperationCode", "PermittedResourceKind", "PermissionPolicyVersion" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Org_RolePermission_OrganizationId_PermissionId",
                schema: "dbo",
                table: "Org_RolePermission",
                columns: new[] { "OrganizationId", "PermissionId" });

            migrationBuilder.CreateIndex(
                name: "IX_Org_RolePermission_OrganizationId_RoleId",
                schema: "dbo",
                table: "Org_RolePermission",
                columns: new[] { "OrganizationId", "RoleId" });

            migrationBuilder.CreateIndex(
                name: "IX_Org_RolePermission_RoleId_PermissionId_RoleVersion",
                schema: "dbo",
                table: "Org_RolePermission",
                columns: new[] { "RoleId", "PermissionId", "RoleVersion" },
                unique: true);

            // Cross-module references follow the approved dependency matrix (ORG may depend on IAM).
            migrationBuilder.AddForeignKey(
                name: "FK_Org_Membership_Iam_Account_AccountId",
                schema: "dbo",
                table: "Org_Membership",
                columns: new[] { "AccountId" },
                principalSchema: "dbo",
                principalTable: "Iam_Account",
                principalColumns: new[] { "AccountId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Org_BrokerageTenant",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "Org_MembershipRoleGrant",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "Org_RolePermission",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "Org_Membership",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "Org_OrganizationRole",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "Org_Permission",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "Org_Organization",
                schema: "dbo");
        }
    }
}
