using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Asm.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class LinkFinancialReassessmentToReport : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "PreviousAssignmentId",
                schema: "dbo",
                table: "Asm_AssessmentOffer",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PreviousReportVersion",
                schema: "dbo",
                table: "Asm_AssessmentOffer",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReassessmentReason",
                schema: "dbo",
                table: "Asm_AssessmentOffer",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Asm_AssessmentOffer_OwnerTenantId_CaseId_PreviousAssignmentId_PreviousReportVersion",
                schema: "dbo",
                table: "Asm_AssessmentOffer",
                columns: new[] { "OwnerTenantId", "CaseId", "PreviousAssignmentId", "PreviousReportVersion" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_Asm_AssessmentOffer_Reassessment",
                schema: "dbo",
                table: "Asm_AssessmentOffer",
                sql: "([PreviousAssignmentId] IS NULL AND [PreviousReportVersion] IS NULL AND [ReassessmentReason] IS NULL)\r\nOR ([PreviousAssignmentId] IS NOT NULL AND [PreviousReportVersion] IS NOT NULL\r\n    AND [PreviousReportVersion] > 0 AND [ReassessmentReason] IS NOT NULL)");

            migrationBuilder.AddForeignKey(
                name: "FK_Asm_AssessmentOffer_Asm_ReportVersion_OwnerTenantId_CaseId_PreviousAssignmentId_PreviousReportVersion",
                schema: "dbo",
                table: "Asm_AssessmentOffer",
                columns: new[] { "OwnerTenantId", "CaseId", "PreviousAssignmentId", "PreviousReportVersion" },
                principalSchema: "dbo",
                principalTable: "Asm_ReportVersion",
                principalColumns: new[] { "OwnerTenantId", "CaseId", "AssignmentId", "VersionNumber" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Asm_AssessmentOffer_Asm_ReportVersion_OwnerTenantId_CaseId_PreviousAssignmentId_PreviousReportVersion",
                schema: "dbo",
                table: "Asm_AssessmentOffer");

            migrationBuilder.DropIndex(
                name: "IX_Asm_AssessmentOffer_OwnerTenantId_CaseId_PreviousAssignmentId_PreviousReportVersion",
                schema: "dbo",
                table: "Asm_AssessmentOffer");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Asm_AssessmentOffer_Reassessment",
                schema: "dbo",
                table: "Asm_AssessmentOffer");

            migrationBuilder.DropColumn(
                name: "PreviousAssignmentId",
                schema: "dbo",
                table: "Asm_AssessmentOffer");

            migrationBuilder.DropColumn(
                name: "PreviousReportVersion",
                schema: "dbo",
                table: "Asm_AssessmentOffer");

            migrationBuilder.DropColumn(
                name: "ReassessmentReason",
                schema: "dbo",
                table: "Asm_AssessmentOffer");
        }
    }
}
