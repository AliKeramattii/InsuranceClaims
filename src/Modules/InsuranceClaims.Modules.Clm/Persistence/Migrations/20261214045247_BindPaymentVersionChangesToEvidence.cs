using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Clm.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class BindPaymentVersionChangesToEvidence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ChangeEvidenceDocumentId",
                schema: "dbo",
                table: "Clm_ClaimPaymentVersion",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ChangeEvidenceVersionId",
                schema: "dbo",
                table: "Clm_ClaimPaymentVersion",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Clm_ClaimPaymentVersion_ChangeEvidence",
                schema: "dbo",
                table: "Clm_ClaimPaymentVersion",
                sql: "([ChangeEvidenceDocumentId] IS NULL AND [ChangeEvidenceVersionId] IS NULL)\nOR ([VersionNumber] > 1 AND [ChangeEvidenceDocumentId] IS NOT NULL AND [ChangeEvidenceVersionId] IS NOT NULL\n    AND [Reason] IS NOT NULL AND LEN([Reason]) > 0)");

            migrationBuilder.AddForeignKey(
                name: "FK_Clm_ClaimPaymentVersion_ChangeEvidence",
                schema: "dbo",
                table: "Clm_ClaimPaymentVersion",
                columns: new[] { "OwnerTenantId", "CaseId", "ChangeEvidenceDocumentId", "ChangeEvidenceVersionId" },
                principalSchema: "dbo",
                principalTable: "Doc_DocumentVersion",
                principalColumns: new[] { "OwnerTenantId", "CaseId", "DocumentId", "VersionId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM dbo.Clm_ClaimPaymentVersion WHERE ChangeEvidenceVersionId IS NOT NULL)
                    THROW 51000, 'Cannot downgrade after evidence for a payment change has been recorded.', 1;
                """);

            migrationBuilder.DropForeignKey(name: "FK_Clm_ClaimPaymentVersion_ChangeEvidence", schema: "dbo",
                table: "Clm_ClaimPaymentVersion");
            migrationBuilder.DropCheckConstraint(
                name: "CK_Clm_ClaimPaymentVersion_ChangeEvidence",
                schema: "dbo",
                table: "Clm_ClaimPaymentVersion");

            migrationBuilder.DropColumn(
                name: "ChangeEvidenceDocumentId",
                schema: "dbo",
                table: "Clm_ClaimPaymentVersion");

            migrationBuilder.DropColumn(
                name: "ChangeEvidenceVersionId",
                schema: "dbo",
                table: "Clm_ClaimPaymentVersion");
        }
    }
}
