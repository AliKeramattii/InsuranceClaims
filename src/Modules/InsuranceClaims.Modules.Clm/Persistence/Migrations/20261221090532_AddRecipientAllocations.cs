using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Clm.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class AddRecipientAllocations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Clm_RecipientAllocation",
                schema: "dbo",
                columns: table => new
                {
                    OwnerTenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DecisionVersion = table.Column<int>(type: "int", nullable: false),
                    PartyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AmountRials = table.Column<decimal>(type: "decimal(19,0)", precision: 19, scale: 0, nullable: false),
                    EvidenceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EvidenceVersionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Clm_RecipientAllocation", x => new { x.OwnerTenantId, x.CaseId, x.RequestId, x.DecisionVersion, x.PartyId });
                    table.CheckConstraint("CK_Clm_RecipientAllocation_Positive", "[AmountRials] > 0");
                    table.ForeignKey(
                        name: "FK_Clm_RecipientAllocation_Clm_ClaimAmountDecision_OwnerTenantId_CaseId_RequestId_DecisionVersion",
                        columns: x => new { x.OwnerTenantId, x.CaseId, x.RequestId, x.DecisionVersion },
                        principalSchema: "dbo",
                        principalTable: "Clm_ClaimAmountDecision",
                        principalColumns: new[] { "OwnerTenantId", "CaseId", "RequestId", "VersionNumber" },
                        onDelete: ReferentialAction.Restrict);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Clm_RecipientAllocation",
                schema: "dbo");
        }
    }
}
