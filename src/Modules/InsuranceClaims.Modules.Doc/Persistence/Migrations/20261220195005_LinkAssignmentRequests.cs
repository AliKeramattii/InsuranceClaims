using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Doc.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class LinkAssignmentRequests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "SourceAssignmentId",
                schema: "dbo",
                table: "Doc_DocumentRequest",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Doc_DocumentRequest_Asm_Assignment", schema: "dbo", table: "Doc_DocumentRequest",
                columns: new[] { "OwnerTenantId", "CaseId", "SourceAssignmentId" },
                principalSchema: "dbo", principalTable: "Asm_Assignment",
                principalColumns: new[] { "OwnerTenantId", "CaseId", "AssignmentId" },
                onDelete: ReferentialAction.Restrict);
            migrationBuilder.CreateIndex(
                name: "IX_Doc_DocumentRequest_OwnerTenantId_CaseId_SourceAssignmentId",
                schema: "dbo",
                table: "Doc_DocumentRequest",
                columns: new[] { "OwnerTenantId", "CaseId", "SourceAssignmentId" },
                filter: "[SourceAssignmentId] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Doc_DocumentRequest_Asm_Assignment", schema: "dbo", table: "Doc_DocumentRequest");
            migrationBuilder.DropIndex(
                name: "IX_Doc_DocumentRequest_OwnerTenantId_CaseId_SourceAssignmentId",
                schema: "dbo",
                table: "Doc_DocumentRequest");

            migrationBuilder.DropColumn(
                name: "SourceAssignmentId",
                schema: "dbo",
                table: "Doc_DocumentRequest");
        }
    }
}
