using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Iam.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class IndexOrganizationSessions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_Iam_ReferenceSession_ActingOrganizationId_SessionState",
                schema: "dbo",
                table: "Iam_ReferenceSession",
                columns: new[] { "ActingOrganizationId", "SessionState" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Iam_ReferenceSession_ActingOrganizationId_SessionState",
                schema: "dbo",
                table: "Iam_ReferenceSession");
        }
    }
}
