using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Case.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class AddCaseReopenHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "DecisionReason",
                schema: "dbo",
                table: "Case_CaseHistory",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Case_CaseHistory_Reopen",
                schema: "dbo",
                table: "Case_CaseHistory",
                sql: "[ChangeKind] <> 'CaseReopened' OR ([BeforeState] IS NOT NULL AND [BeforeState] = 'Closed'\r\n    AND [AfterState] = 'Open' AND [DecisionReason] IS NOT NULL AND LEN([DecisionReason]) > 0)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Case_CaseHistory_Reopen",
                schema: "dbo",
                table: "Case_CaseHistory");

            migrationBuilder.DropColumn(
                name: "DecisionReason",
                schema: "dbo",
                table: "Case_CaseHistory");
        }
    }
}
