using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Clm.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class AddClaimReferralDestination : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "InsurerOrganizationId",
                schema: "dbo",
                table: "Clm_ClaimVersion",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Clm_ClaimVersion_InsurerOrganizationId",
                schema: "dbo",
                table: "Clm_ClaimVersion",
                column: "InsurerOrganizationId");

            migrationBuilder.AddForeignKey(
                name: "FK_Clm_ClaimVersion_Org_Organization_InsurerOrganizationId",
                schema: "dbo",
                table: "Clm_ClaimVersion",
                column: "InsurerOrganizationId",
                principalSchema: "dbo",
                principalTable: "Org_Organization",
                principalColumn: "OrganizationId",
                onDelete: ReferentialAction.NoAction);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Clm_ClaimVersion_Org_Organization_InsurerOrganizationId",
                schema: "dbo",
                table: "Clm_ClaimVersion");

            migrationBuilder.DropIndex(
                name: "IX_Clm_ClaimVersion_InsurerOrganizationId",
                schema: "dbo",
                table: "Clm_ClaimVersion");

            migrationBuilder.DropColumn(
                name: "InsurerOrganizationId",
                schema: "dbo",
                table: "Clm_ClaimVersion");
        }
    }
}
