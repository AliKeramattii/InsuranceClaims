using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Iam.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class AddPlatformOrganizationSessions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Iam_ReferenceSession_Context",
                schema: "dbo",
                table: "Iam_ReferenceSession");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Iam_ReferenceSession_Lifetime",
                schema: "dbo",
                table: "Iam_ReferenceSession");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Iam_ReferenceSession_PersonalTenant",
                schema: "dbo",
                table: "Iam_ReferenceSession");

            migrationBuilder.AddColumn<Guid>(
                name: "PlatformGrantId",
                schema: "dbo",
                table: "Iam_ReferenceSession",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "Iam_PlatformRoleGrant",
                schema: "dbo",
                columns: table => new
                {
                    PlatformGrantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AuthorityDecisionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OwnerApprovalEvidenceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    IdentityEvidenceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RoleCode = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    GrantState = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    EffectiveFrom = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    EffectiveUntil = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Iam_PlatformRoleGrant", x => x.PlatformGrantId);
                    table.UniqueConstraint("AK_Iam_PlatformRoleGrant_PlatformGrantId_AccountId", x => new { x.PlatformGrantId, x.AccountId });
                    table.CheckConstraint("CK_Iam_PlatformRoleGrant_Effective", "[EffectiveUntil] IS NULL OR [EffectiveUntil] > [EffectiveFrom]");
                    table.CheckConstraint("CK_Iam_PlatformRoleGrant_EffectiveFrom_Utc", "DATEPART(tzoffset, [EffectiveFrom]) = 0");
                    table.CheckConstraint("CK_Iam_PlatformRoleGrant_EffectiveUntil_Utc", "DATEPART(tzoffset, [EffectiveUntil]) = 0");
                    table.CheckConstraint("CK_Iam_PlatformRoleGrant_Evidence", "[AuthorityDecisionId] <> '00000000-0000-0000-0000-000000000000' AND [OwnerApprovalEvidenceId] <> '00000000-0000-0000-0000-000000000000' AND [IdentityEvidenceId] <> '00000000-0000-0000-0000-000000000000'");
                    table.CheckConstraint("CK_Iam_PlatformRoleGrant_State", "[RoleCode] = 'PlatformSuperAdmin' AND [GrantState] IN ('Active','Suspended','Revoked')");
                    table.ForeignKey(
                        name: "FK_Iam_PlatformRoleGrant_Iam_Account_AccountId",
                        column: x => x.AccountId,
                        principalSchema: "dbo",
                        principalTable: "Iam_Account",
                        principalColumn: "AccountId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Iam_ReferenceSession_PlatformGrantId_AccountId",
                schema: "dbo",
                table: "Iam_ReferenceSession",
                columns: new[] { "PlatformGrantId", "AccountId" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_Iam_ReferenceSession_Context",
                schema: "dbo",
                table: "Iam_ReferenceSession",
                sql: "([ContextKind] = 'Personal' AND [MembershipId] IS NULL AND [ActingOrganizationId] IS NULL AND [PlatformGrantId] IS NULL) OR ([ContextKind] = 'Organization' AND [MembershipId] IS NOT NULL AND [ActingOrganizationId] IS NOT NULL AND [PlatformGrantId] IS NULL) OR ([ContextKind] = 'Platform' AND [MembershipId] IS NULL AND [ActingOrganizationId] IS NULL AND [PlatformGrantId] IS NOT NULL AND [AuthLevel] = 'Mfa')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Iam_ReferenceSession_Lifetime",
                schema: "dbo",
                table: "Iam_ReferenceSession",
                sql: "[AbsoluteExpiresAt] > [EstablishedAt] AND [AbsoluteExpiresAt] <= DATEADD(hour, CASE [ContextKind] WHEN 'Personal' THEN 2 WHEN 'Platform' THEN 4 ELSE 8 END, [EstablishedAt]) AND [IdleExpiresAt] <= [AbsoluteExpiresAt]");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Iam_ReferenceSession_PersonalTenant",
                schema: "dbo",
                table: "Iam_ReferenceSession",
                sql: "([ContextKind] = 'Personal' AND ([PersonalTenantId] IS NOT NULL OR [SessionState] <> 'Active')) OR ([ContextKind] IN ('Organization','Platform') AND [PersonalTenantId] IS NULL)");

            migrationBuilder.CreateIndex(
                name: "IX_Iam_PlatformRoleGrant_AccountId",
                schema: "dbo",
                table: "Iam_PlatformRoleGrant",
                column: "AccountId",
                unique: true,
                filter: "[GrantState] = 'Active'");

            migrationBuilder.CreateIndex(
                name: "IX_Iam_PlatformRoleGrant_AuthorityDecisionId",
                schema: "dbo",
                table: "Iam_PlatformRoleGrant",
                column: "AuthorityDecisionId",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Iam_ReferenceSession_Iam_PlatformRoleGrant_PlatformGrantId_AccountId",
                schema: "dbo",
                table: "Iam_ReferenceSession",
                columns: new[] { "PlatformGrantId", "AccountId" },
                principalSchema: "dbo",
                principalTable: "Iam_PlatformRoleGrant",
                principalColumns: new[] { "PlatformGrantId", "AccountId" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The previous schema cannot represent platform sessions. Their audit history remains.
            migrationBuilder.Sql("DELETE FROM dbo.Iam_ReferenceSession WHERE ContextKind = 'Platform';");
            migrationBuilder.Sql("""
                UPDATE dbo.Iam_AuthenticationChallenge SET ChallengeState = 'Revoked'
                WHERE PurposeCode = 'PlatformSignIn' AND ChallengeState = 'Active';
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_Iam_ReferenceSession_Iam_PlatformRoleGrant_PlatformGrantId_AccountId",
                schema: "dbo",
                table: "Iam_ReferenceSession");

            migrationBuilder.DropTable(
                name: "Iam_PlatformRoleGrant",
                schema: "dbo");

            migrationBuilder.DropIndex(
                name: "IX_Iam_ReferenceSession_PlatformGrantId_AccountId",
                schema: "dbo",
                table: "Iam_ReferenceSession");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Iam_ReferenceSession_Context",
                schema: "dbo",
                table: "Iam_ReferenceSession");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Iam_ReferenceSession_Lifetime",
                schema: "dbo",
                table: "Iam_ReferenceSession");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Iam_ReferenceSession_PersonalTenant",
                schema: "dbo",
                table: "Iam_ReferenceSession");

            migrationBuilder.DropColumn(
                name: "PlatformGrantId",
                schema: "dbo",
                table: "Iam_ReferenceSession");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Iam_ReferenceSession_Context",
                schema: "dbo",
                table: "Iam_ReferenceSession",
                sql: "([ContextKind] = 'Personal' AND [MembershipId] IS NULL AND [ActingOrganizationId] IS NULL) OR ([ContextKind] = 'Organization' AND [MembershipId] IS NOT NULL AND [ActingOrganizationId] IS NOT NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Iam_ReferenceSession_Lifetime",
                schema: "dbo",
                table: "Iam_ReferenceSession",
                sql: "[AbsoluteExpiresAt] > [EstablishedAt] AND [AbsoluteExpiresAt] <= DATEADD(hour, CASE [ContextKind] WHEN 'Personal' THEN 2 ELSE 8 END, [EstablishedAt]) AND [IdleExpiresAt] <= [AbsoluteExpiresAt]");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Iam_ReferenceSession_PersonalTenant",
                schema: "dbo",
                table: "Iam_ReferenceSession",
                sql: "([ContextKind] = 'Personal' AND ([PersonalTenantId] IS NOT NULL OR [SessionState] <> 'Active')) OR ([ContextKind] = 'Organization' AND [PersonalTenantId] IS NULL)");
        }
    }
}
