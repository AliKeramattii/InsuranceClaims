using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Clm.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class AddClaimDiscrepancyInvestigationsAndCancellation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Clm_ClaimDisposition_Outcome",
                schema: "dbo",
                table: "Clm_ClaimDisposition");

            migrationBuilder.CreateTable(
                name: "Clm_ClaimPaymentDiscrepancyInvestigation",
                schema: "dbo",
                columns: table => new
                {
                    OwnerTenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PaymentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DiscrepancyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    StartedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    StartedByAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Clm_ClaimPaymentDiscrepancyInvestigation", x => new { x.OwnerTenantId, x.CaseId, x.RequestId, x.PaymentId, x.DiscrepancyId });
                    table.CheckConstraint("CK_Clm_ClaimPaymentDiscrepancyInvestigation_Reason", "LEN([Reason]) > 0");
                    table.CheckConstraint("CK_Clm_ClaimPaymentDiscrepancyInvestigation_StartedAt_Utc", "DATEPART(tzoffset, [StartedAt]) = 0");
                    table.ForeignKey(
                        name: "FK_Clm_ClaimPaymentDiscrepancyInvestigation_Clm_ClaimPaymentDiscrepancy_OwnerTenantId_CaseId_RequestId_PaymentId_DiscrepancyId",
                        columns: x => new { x.OwnerTenantId, x.CaseId, x.RequestId, x.PaymentId, x.DiscrepancyId },
                        principalSchema: "dbo",
                        principalTable: "Clm_ClaimPaymentDiscrepancy",
                        principalColumns: new[] { "OwnerTenantId", "CaseId", "RequestId", "PaymentId", "DiscrepancyId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Clm_ClaimPaymentDiscrepancyInvestigation_Iam_Account",
                        column: x => x.StartedByAccountId,
                        principalSchema: "dbo",
                        principalTable: "Iam_Account",
                        principalColumn: "AccountId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_Clm_ClaimDisposition_Outcome",
                schema: "dbo",
                table: "Clm_ClaimDisposition",
                sql: "[Outcome] IN ('Settled', 'ZeroApproved', 'FinalRejectionResolved', 'Cancelled')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM dbo.Clm_ClaimPaymentDiscrepancyInvestigation)
                    OR EXISTS (SELECT 1 FROM dbo.Clm_ClaimDisposition WHERE Outcome = 'Cancelled')
                    THROW 51000, 'Claim investigation or cancellation history prevents rollback.', 1;
                """);

            migrationBuilder.DropTable(
                name: "Clm_ClaimPaymentDiscrepancyInvestigation",
                schema: "dbo");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Clm_ClaimDisposition_Outcome",
                schema: "dbo",
                table: "Clm_ClaimDisposition");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Clm_ClaimDisposition_Outcome",
                schema: "dbo",
                table: "Clm_ClaimDisposition",
                sql: "[Outcome] IN ('Settled', 'ZeroApproved', 'FinalRejectionResolved')");
        }
    }
}
