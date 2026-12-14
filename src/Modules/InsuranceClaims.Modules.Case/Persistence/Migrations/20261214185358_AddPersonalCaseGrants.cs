using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Case.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class AddPersonalCaseGrants : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Case_PersonalCaseGrant",
                schema: "dbo",
                columns: table => new
                {
                    OwnerTenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    GrantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PartyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ApprovedByAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EvidenceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DecisionReference = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EffectiveFrom = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    RevokedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    RevocationReference = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Case_PersonalCaseGrant", x => new { x.OwnerTenantId, x.CaseId, x.GrantId });
                    table.CheckConstraint("CK_Case_PersonalCaseGrant_EffectiveFrom_Utc", "DATEPART(tzoffset, [EffectiveFrom]) = 0");
                    table.CheckConstraint("CK_Case_PersonalCaseGrant_ExpiresAt_Utc", "DATEPART(tzoffset, [ExpiresAt]) = 0");
                    table.CheckConstraint("CK_Case_PersonalCaseGrant_Expiry", "[ExpiresAt] > [EffectiveFrom]");
                    table.CheckConstraint("CK_Case_PersonalCaseGrant_Revocation", "([RevokedAt] IS NULL OR [RevokedAt] >= [EffectiveFrom]) AND ([RevocationReference] IS NULL OR [RevokedAt] IS NOT NULL)");
                    table.CheckConstraint("CK_Case_PersonalCaseGrant_RevokedAt_Utc", "DATEPART(tzoffset, [RevokedAt]) = 0");
                    table.ForeignKey(
                        name: "FK_Case_PersonalCaseGrant_Case_CaseRecord_OwnerTenantId_CaseId",
                        columns: x => new { x.OwnerTenantId, x.CaseId },
                        principalSchema: "dbo",
                        principalTable: "Case_CaseRecord",
                        principalColumns: new[] { "OwnerTenantId", "CaseId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddForeignKey(
                name: "FK_Case_PersonalCaseGrant_Iam_Account_AccountId",
                schema: "dbo",
                table: "Case_PersonalCaseGrant",
                column: "AccountId",
                principalSchema: "dbo",
                principalTable: "Iam_Account",
                principalColumn: "AccountId");

            migrationBuilder.AddForeignKey(
                name: "FK_Case_PersonalCaseGrant_Iam_Account_ApprovedByAccountId",
                schema: "dbo",
                table: "Case_PersonalCaseGrant",
                column: "ApprovedByAccountId",
                principalSchema: "dbo",
                principalTable: "Iam_Account",
                principalColumn: "AccountId");

            migrationBuilder.CreateIndex(
                name: "IX_Case_PersonalCaseGrant_OwnerTenantId_AccountId_CaseId",
                schema: "dbo",
                table: "Case_PersonalCaseGrant",
                columns: new[] { "OwnerTenantId", "AccountId", "CaseId" });

            migrationBuilder.CreateIndex(
                name: "IX_Case_PersonalCaseGrant_OwnerTenantId_CaseId_PartyId",
                schema: "dbo",
                table: "Case_PersonalCaseGrant",
                columns: new[] { "OwnerTenantId", "CaseId", "PartyId" },
                unique: true,
                filter: "[RevokedAt] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Case_PersonalCaseGrant_OwnerTenantId_EvidenceId",
                schema: "dbo",
                table: "Case_PersonalCaseGrant",
                columns: new[] { "OwnerTenantId", "EvidenceId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Case_PersonalCaseGrant",
                schema: "dbo");
        }
    }
}
