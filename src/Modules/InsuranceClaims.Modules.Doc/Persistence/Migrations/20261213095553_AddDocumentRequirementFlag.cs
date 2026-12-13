using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Doc.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class AddDocumentRequirementFlag : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsRequired",
                schema: "dbo",
                table: "Doc_DocumentRequestItem",
                type: "bit",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsRequired",
                schema: "dbo",
                table: "Doc_DocumentRequestItem");
        }
    }
}
