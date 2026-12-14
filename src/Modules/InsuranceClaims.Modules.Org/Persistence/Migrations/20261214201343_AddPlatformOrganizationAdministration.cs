using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Org.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class AddPlatformOrganizationAdministration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "AdminNominationEvidenceId",
                schema: "dbo",
                table: "Org_Organization",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "InitialAdministratorGrantId",
                schema: "dbo",
                table: "Org_Organization",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Org_Organization_OrganizationType",
                schema: "dbo",
                table: "Org_Organization",
                column: "OrganizationType");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Org_Organization_OrganizationType",
                schema: "dbo",
                table: "Org_Organization");

            migrationBuilder.DropColumn(
                name: "AdminNominationEvidenceId",
                schema: "dbo",
                table: "Org_Organization");

            migrationBuilder.DropColumn(
                name: "InitialAdministratorGrantId",
                schema: "dbo",
                table: "Org_Organization");
        }
    }
}
