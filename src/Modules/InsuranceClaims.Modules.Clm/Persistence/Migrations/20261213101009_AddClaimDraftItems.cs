using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Clm.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class AddClaimDraftItems : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Clm_ClaimDraftItem",
                schema: "dbo",
                columns: table => new
                {
                    OwnerTenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ClaimVersionNumber = table.Column<int>(type: "int", nullable: false),
                    ItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Position = table.Column<int>(type: "int", nullable: false),
                    Description = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    AffectedPartyId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Clm_ClaimDraftItem", x => new { x.OwnerTenantId, x.CaseId, x.RequestId, x.ClaimVersionNumber, x.ItemId });
                    table.CheckConstraint("CK_Clm_ClaimDraftItem_Description", "LEN([Description]) > 0");
                    table.CheckConstraint("CK_Clm_ClaimDraftItem_Position", "[Position] > 0");
                    table.ForeignKey(
                        name: "FK_Clm_ClaimDraftItem_Clm_ClaimVersion_OwnerTenantId_CaseId_RequestId_ClaimVersionNumber",
                        columns: x => new { x.OwnerTenantId, x.CaseId, x.RequestId, x.ClaimVersionNumber },
                        principalSchema: "dbo",
                        principalTable: "Clm_ClaimVersion",
                        principalColumns: new[] { "OwnerTenantId", "CaseId", "RequestId", "VersionNumber" },
                        onDelete: ReferentialAction.Restrict);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Clm_ClaimDraftItem",
                schema: "dbo");
        }
    }
}
