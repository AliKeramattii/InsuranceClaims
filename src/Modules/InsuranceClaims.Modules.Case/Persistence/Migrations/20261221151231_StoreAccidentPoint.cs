using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Case.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class StoreAccidentPoint : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "Latitude",
                schema: "dbo",
                table: "Case_CaseRecord",
                type: "decimal(9,6)",
                precision: 9,
                scale: 6,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "Longitude",
                schema: "dbo",
                table: "Case_CaseRecord",
                type: "decimal(9,6)",
                precision: 9,
                scale: 6,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Case_CaseRecord_Point",
                schema: "dbo",
                table: "Case_CaseRecord",
                sql: "([Latitude] IS NULL AND [Longitude] IS NULL) OR ([Latitude] IS NOT NULL AND [Longitude] IS NOT NULL AND [Latitude] BETWEEN -90 AND 90 AND [Longitude] BETWEEN -180 AND 180)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Case_CaseRecord_Point",
                schema: "dbo",
                table: "Case_CaseRecord");

            migrationBuilder.DropColumn(
                name: "Latitude",
                schema: "dbo",
                table: "Case_CaseRecord");

            migrationBuilder.DropColumn(
                name: "Longitude",
                schema: "dbo",
                table: "Case_CaseRecord");
        }
    }
}
