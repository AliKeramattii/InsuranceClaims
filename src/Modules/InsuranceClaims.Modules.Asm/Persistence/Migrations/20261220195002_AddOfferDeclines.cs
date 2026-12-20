using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Asm.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class AddOfferDeclines : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Asm_OfferDecline",
                schema: "dbo",
                columns: table => new
                {
                    OwnerTenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OfferId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DeclinedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.ForeignKey(name: "FK_Asm_OfferDecline_Iam_Account", column: x => x.AccountId,
                        principalSchema: "dbo", principalTable: "Iam_Account", principalColumn: "AccountId",
                        onDelete: ReferentialAction.Restrict);
                    table.PrimaryKey("PK_Asm_OfferDecline", x => new { x.OwnerTenantId, x.CaseId, x.OfferId, x.AccountId });
                    table.CheckConstraint("CK_Asm_OfferDecline_DeclinedAt_Utc", "DATEPART(tzoffset, [DeclinedAt]) = 0");
                    table.ForeignKey(
                        name: "FK_Asm_OfferDecline_Asm_AssessmentOffer_OwnerTenantId_CaseId_OfferId",
                        columns: x => new { x.OwnerTenantId, x.CaseId, x.OfferId },
                        principalSchema: "dbo",
                        principalTable: "Asm_AssessmentOffer",
                        principalColumns: new[] { "OwnerTenantId", "CaseId", "OfferId" },
                        onDelete: ReferentialAction.Restrict);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Asm_OfferDecline",
                schema: "dbo");
        }
    }
}
