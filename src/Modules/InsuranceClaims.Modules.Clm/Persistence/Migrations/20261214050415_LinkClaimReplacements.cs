using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Clm.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class LinkClaimReplacements : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ReplacementReason",
                schema: "dbo",
                table: "Clm_ClaimRequest",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ReplacesRequestId",
                schema: "dbo",
                table: "Clm_ClaimRequest",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Clm_ClaimRequest_OwnerTenantId_CaseId_ReplacesRequestId",
                schema: "dbo",
                table: "Clm_ClaimRequest",
                columns: new[] { "OwnerTenantId", "CaseId", "ReplacesRequestId" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_Clm_ClaimRequest_Replacement",
                schema: "dbo",
                table: "Clm_ClaimRequest",
                sql: "([ReplacesRequestId] IS NULL AND [ReplacementReason] IS NULL)\nOR ([ReplacesRequestId] IS NOT NULL AND [ReplacesRequestId] <> [RequestId]\n    AND [ReplacementReason] IS NOT NULL AND LEN([ReplacementReason]) > 0)");

            migrationBuilder.AddForeignKey(
                name: "FK_Clm_ClaimRequest_Clm_ClaimRequest_OwnerTenantId_CaseId_ReplacesRequestId",
                schema: "dbo",
                table: "Clm_ClaimRequest",
                columns: new[] { "OwnerTenantId", "CaseId", "ReplacesRequestId" },
                principalSchema: "dbo",
                principalTable: "Clm_ClaimRequest",
                principalColumns: new[] { "OwnerTenantId", "CaseId", "RequestId" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM dbo.Clm_ClaimRequest WHERE ReplacesRequestId IS NOT NULL)
                    THROW 51000, 'Cannot downgrade after a linked claim replacement has been created.', 1;
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_Clm_ClaimRequest_Clm_ClaimRequest_OwnerTenantId_CaseId_ReplacesRequestId",
                schema: "dbo",
                table: "Clm_ClaimRequest");

            migrationBuilder.DropIndex(
                name: "IX_Clm_ClaimRequest_OwnerTenantId_CaseId_ReplacesRequestId",
                schema: "dbo",
                table: "Clm_ClaimRequest");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Clm_ClaimRequest_Replacement",
                schema: "dbo",
                table: "Clm_ClaimRequest");

            migrationBuilder.DropColumn(
                name: "ReplacementReason",
                schema: "dbo",
                table: "Clm_ClaimRequest");

            migrationBuilder.DropColumn(
                name: "ReplacesRequestId",
                schema: "dbo",
                table: "Clm_ClaimRequest");
        }
    }
}
