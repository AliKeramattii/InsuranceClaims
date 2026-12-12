using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Case.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class AddCaseReview : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Case_CaseReview",
                schema: "dbo",
                columns: table => new
                {
                    OwnerTenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ConfirmedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ConfirmedByAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Case_CaseReview", x => new { x.OwnerTenantId, x.CaseId });
                    table.CheckConstraint("CK_Case_CaseReview_ConfirmedAt_Utc", "DATEPART(tzoffset, [ConfirmedAt]) = 0");
                    table.ForeignKey(
                        name: "FK_Case_CaseReview_Case_CaseRecord_OwnerTenantId_CaseId",
                        columns: x => new { x.OwnerTenantId, x.CaseId },
                        principalSchema: "dbo",
                        principalTable: "Case_CaseRecord",
                        principalColumns: new[] { "OwnerTenantId", "CaseId" },
                        onDelete: ReferentialAction.Restrict);
                });

            // The account belongs to another module, so the model does not know this key.
            migrationBuilder.AddForeignKey(
                name: "FK_Case_CaseReview_Iam_Account_ConfirmedByAccountId",
                schema: "dbo",
                table: "Case_CaseReview",
                column: "ConfirmedByAccountId",
                principalSchema: "dbo",
                principalTable: "Iam_Account",
                principalColumn: "AccountId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Case_CaseReview",
                schema: "dbo");
        }
    }
}
