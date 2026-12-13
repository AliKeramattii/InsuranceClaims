using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Asm.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class AddDirectFinancialReassessment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsDirectAssignment",
                schema: "dbo",
                table: "Asm_AssessmentOffer",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Asm_AssessmentOffer_DirectAssignment",
                schema: "dbo",
                table: "Asm_AssessmentOffer",
                sql: "[IsDirectAssignment] = 0 OR ([State] = 'Accepted' AND [PreviousAssignmentId] IS NOT NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Asm_AssessmentOffer_DirectAssignment",
                schema: "dbo",
                table: "Asm_AssessmentOffer");

            migrationBuilder.DropColumn(
                name: "IsDirectAssignment",
                schema: "dbo",
                table: "Asm_AssessmentOffer");
        }
    }
}
