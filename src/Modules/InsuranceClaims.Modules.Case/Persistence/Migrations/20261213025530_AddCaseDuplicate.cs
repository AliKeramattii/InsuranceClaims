using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Case.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class AddCaseDuplicate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Case_CaseDuplicate",
                schema: "dbo",
                columns: table => new
                {
                    OwnerTenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OriginalCaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    DecidedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    DecidedByAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Case_CaseDuplicate", x => new { x.OwnerTenantId, x.CaseId });
                    table.CheckConstraint("CK_Case_CaseDuplicate_DecidedAt_Utc", "DATEPART(tzoffset, [DecidedAt]) = 0");
                    table.CheckConstraint("CK_Case_CaseDuplicate_NotItself", "[CaseId] <> [OriginalCaseId]");
                    table.ForeignKey(
                        name: "FK_Case_CaseDuplicate_Case_CaseRecord_OwnerTenantId_CaseId",
                        columns: x => new { x.OwnerTenantId, x.CaseId },
                        principalSchema: "dbo",
                        principalTable: "Case_CaseRecord",
                        principalColumns: new[] { "OwnerTenantId", "CaseId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Case_CaseDuplicate_Case_CaseRecord_OwnerTenantId_OriginalCaseId",
                        columns: x => new { x.OwnerTenantId, x.OriginalCaseId },
                        principalSchema: "dbo",
                        principalTable: "Case_CaseRecord",
                        principalColumns: new[] { "OwnerTenantId", "CaseId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Case_CaseDuplicate_OwnerTenantId_OriginalCaseId",
                schema: "dbo",
                table: "Case_CaseDuplicate",
                columns: new[] { "OwnerTenantId", "OriginalCaseId" });

            // Accounts and cases belong to other modules, so the model does not know these keys.
            migrationBuilder.AddForeignKey(
                name: "FK_Case_CaseDuplicate_Iam_Account_DecidedByAccountId",
                schema: "dbo",
                table: "Case_CaseDuplicate",
                columns: new[] { "DecidedByAccountId" },
                principalSchema: "dbo",
                principalTable: "Iam_Account",
                principalColumns: new[] { "AccountId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Case_CaseDuplicate",
                schema: "dbo");
        }
    }
}
