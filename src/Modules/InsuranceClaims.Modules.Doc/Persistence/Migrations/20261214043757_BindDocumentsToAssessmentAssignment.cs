using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Doc.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class BindDocumentsToAssessmentAssignment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "SourceAssignmentId",
                schema: "dbo",
                table: "Doc_Document",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Doc_Document_OwnerTenantId_CaseId_SourceAssignmentId",
                schema: "dbo",
                table: "Doc_Document",
                columns: new[] { "OwnerTenantId", "CaseId", "SourceAssignmentId" },
                filter: "[SourceAssignmentId] IS NOT NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_Doc_Document_Asm_Assignment",
                schema: "dbo",
                table: "Doc_Document",
                columns: new[] { "OwnerTenantId", "CaseId", "SourceAssignmentId" },
                principalSchema: "dbo",
                principalTable: "Asm_Assignment",
                principalColumns: new[] { "OwnerTenantId", "CaseId", "AssignmentId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM dbo.Doc_Document WHERE SourceAssignmentId IS NOT NULL)
                    THROW 51000, 'Cannot downgrade after a document has been bound to an assessment assignment.', 1;
                """);

            migrationBuilder.DropForeignKey(name: "FK_Doc_Document_Asm_Assignment", schema: "dbo", table: "Doc_Document");
            migrationBuilder.DropIndex(
                name: "IX_Doc_Document_OwnerTenantId_CaseId_SourceAssignmentId",
                schema: "dbo",
                table: "Doc_Document");

            migrationBuilder.DropColumn(
                name: "SourceAssignmentId",
                schema: "dbo",
                table: "Doc_Document");
        }
    }
}
