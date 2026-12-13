using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Asm.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class AddAssessmentRoundResolution : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ResolutionOutcome",
                schema: "dbo",
                table: "Asm_AssessmentOffer",
                type: "varchar(32)",
                unicode: false,
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ResolutionReason",
                schema: "dbo",
                table: "Asm_AssessmentOffer",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ResolvedAt",
                schema: "dbo",
                table: "Asm_AssessmentOffer",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ResolvedByAccountId",
                schema: "dbo",
                table: "Asm_AssessmentOffer",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Asm_AssessmentOffer_Resolution",
                schema: "dbo",
                table: "Asm_AssessmentOffer",
                sql: "([ResolutionOutcome] IS NULL AND [ResolutionReason] IS NULL\r\n    AND [ResolvedAt] IS NULL AND [ResolvedByAccountId] IS NULL)\r\nOR ([ResolutionOutcome] IS NOT NULL AND [ResolutionOutcome] IN ('Cancelled','Terminated')\r\n    AND [ResolutionReason] IS NOT NULL AND LEN([ResolutionReason]) > 0\r\n    AND [ResolvedAt] IS NOT NULL AND [ResolvedByAccountId] IS NOT NULL AND [State] <> 'Open')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Asm_AssessmentOffer_ResolvedAt_Utc",
                schema: "dbo",
                table: "Asm_AssessmentOffer",
                sql: "DATEPART(tzoffset, [ResolvedAt]) = 0");

            migrationBuilder.AddForeignKey(
                name: "FK_Asm_AssessmentOffer_Iam_Account_ResolvedByAccountId",
                schema: "dbo",
                table: "Asm_AssessmentOffer",
                column: "ResolvedByAccountId",
                principalSchema: "dbo",
                principalTable: "Iam_Account",
                principalColumn: "AccountId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Asm_AssessmentOffer_Iam_Account_ResolvedByAccountId",
                schema: "dbo",
                table: "Asm_AssessmentOffer");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Asm_AssessmentOffer_Resolution",
                schema: "dbo",
                table: "Asm_AssessmentOffer");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Asm_AssessmentOffer_ResolvedAt_Utc",
                schema: "dbo",
                table: "Asm_AssessmentOffer");

            migrationBuilder.DropColumn(
                name: "ResolutionOutcome",
                schema: "dbo",
                table: "Asm_AssessmentOffer");

            migrationBuilder.DropColumn(
                name: "ResolutionReason",
                schema: "dbo",
                table: "Asm_AssessmentOffer");

            migrationBuilder.DropColumn(
                name: "ResolvedAt",
                schema: "dbo",
                table: "Asm_AssessmentOffer");

            migrationBuilder.DropColumn(
                name: "ResolvedByAccountId",
                schema: "dbo",
                table: "Asm_AssessmentOffer");
        }
    }
}
