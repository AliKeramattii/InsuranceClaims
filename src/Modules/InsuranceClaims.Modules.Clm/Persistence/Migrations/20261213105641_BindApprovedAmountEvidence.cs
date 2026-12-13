using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Clm.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class BindApprovedAmountEvidence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "EvidenceDocumentId",
                schema: "dbo",
                table: "Clm_ClaimAmountDecision",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "EvidenceVersionId",
                schema: "dbo",
                table: "Clm_ClaimAmountDecision",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ReferralId",
                schema: "dbo",
                table: "Clm_ClaimAmountDecision",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ResponseSequence",
                schema: "dbo",
                table: "Clm_ClaimAmountDecision",
                type: "int",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Clm_ClaimAmountDecision_OwnerTenantId_ReferralId_ResponseSequence",
                schema: "dbo",
                table: "Clm_ClaimAmountDecision",
                columns: new[] { "OwnerTenantId", "ReferralId", "ResponseSequence" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_Clm_ClaimAmountDecision_Evidence",
                schema: "dbo",
                table: "Clm_ClaimAmountDecision",
                sql: "([ReferralId] IS NULL AND [ResponseSequence] IS NULL AND [EvidenceDocumentId] IS NULL AND [EvidenceVersionId] IS NULL)\nOR ([ReferralId] IS NOT NULL AND [ResponseSequence] IS NOT NULL AND [ResponseSequence] = 2\n    AND [EvidenceDocumentId] IS NOT NULL AND [EvidenceVersionId] IS NOT NULL)");

            migrationBuilder.AddForeignKey(
                name: "FK_Clm_ClaimAmountDecision_Clm_ClaimReviewEvent_OwnerTenantId_ReferralId_ResponseSequence",
                schema: "dbo",
                table: "Clm_ClaimAmountDecision",
                columns: new[] { "OwnerTenantId", "ReferralId", "ResponseSequence" },
                principalSchema: "dbo",
                principalTable: "Clm_ClaimReviewEvent",
                principalColumns: new[] { "OwnerTenantId", "ReferralId", "Sequence" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Clm_ClaimAmountDecision_Doc_DocumentVersion",
                schema: "dbo",
                table: "Clm_ClaimAmountDecision",
                columns: new[] { "OwnerTenantId", "CaseId", "EvidenceDocumentId", "EvidenceVersionId" },
                principalSchema: "dbo",
                principalTable: "Doc_DocumentVersion",
                principalColumns: new[] { "OwnerTenantId", "CaseId", "DocumentId", "VersionId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM dbo.Clm_ClaimAmountDecision WHERE ReferralId IS NOT NULL)
                    THROW 51000, 'Cannot downgrade after approved amount evidence has been recorded.', 1;
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_Clm_ClaimAmountDecision_Doc_DocumentVersion",
                schema: "dbo",
                table: "Clm_ClaimAmountDecision");

            migrationBuilder.DropForeignKey(
                name: "FK_Clm_ClaimAmountDecision_Clm_ClaimReviewEvent_OwnerTenantId_ReferralId_ResponseSequence",
                schema: "dbo",
                table: "Clm_ClaimAmountDecision");

            migrationBuilder.DropIndex(
                name: "IX_Clm_ClaimAmountDecision_OwnerTenantId_ReferralId_ResponseSequence",
                schema: "dbo",
                table: "Clm_ClaimAmountDecision");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Clm_ClaimAmountDecision_Evidence",
                schema: "dbo",
                table: "Clm_ClaimAmountDecision");

            migrationBuilder.DropColumn(
                name: "EvidenceDocumentId",
                schema: "dbo",
                table: "Clm_ClaimAmountDecision");

            migrationBuilder.DropColumn(
                name: "EvidenceVersionId",
                schema: "dbo",
                table: "Clm_ClaimAmountDecision");

            migrationBuilder.DropColumn(
                name: "ReferralId",
                schema: "dbo",
                table: "Clm_ClaimAmountDecision");

            migrationBuilder.DropColumn(
                name: "ResponseSequence",
                schema: "dbo",
                table: "Clm_ClaimAmountDecision");
        }
    }
}
