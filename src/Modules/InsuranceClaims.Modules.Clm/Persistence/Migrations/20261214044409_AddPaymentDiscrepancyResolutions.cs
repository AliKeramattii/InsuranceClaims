using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Clm.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class AddPaymentDiscrepancyResolutions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Clm_ClaimPaymentDiscrepancyResolution",
                schema: "dbo",
                columns: table => new
                {
                    OwnerTenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PaymentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DiscrepancyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EvidenceDocumentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EvidenceVersionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    ResolvedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ResolvedByAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Clm_ClaimPaymentDiscrepancyResolution", x => new { x.OwnerTenantId, x.CaseId, x.RequestId, x.PaymentId, x.DiscrepancyId });
                    table.CheckConstraint("CK_Clm_ClaimPaymentDiscrepancyResolution_Reason", "LEN([Reason]) > 0");
                    table.CheckConstraint("CK_Clm_ClaimPaymentDiscrepancyResolution_ResolvedAt_Utc", "DATEPART(tzoffset, [ResolvedAt]) = 0");
                    table.ForeignKey(
                        name: "FK_Clm_ClaimPaymentDiscrepancyResolution_Clm_ClaimPaymentDiscrepancy_OwnerTenantId_CaseId_RequestId_PaymentId_DiscrepancyId",
                        columns: x => new { x.OwnerTenantId, x.CaseId, x.RequestId, x.PaymentId, x.DiscrepancyId },
                        principalSchema: "dbo",
                        principalTable: "Clm_ClaimPaymentDiscrepancy",
                        principalColumns: new[] { "OwnerTenantId", "CaseId", "RequestId", "PaymentId", "DiscrepancyId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Clm_ClaimPaymentDiscrepancyResolution_Doc_DocumentVersion",
                        columns: x => new { x.OwnerTenantId, x.CaseId, x.EvidenceDocumentId, x.EvidenceVersionId },
                        principalSchema: "dbo",
                        principalTable: "Doc_DocumentVersion",
                        principalColumns: new[] { "OwnerTenantId", "CaseId", "DocumentId", "VersionId" });
                    table.ForeignKey(
                        name: "FK_Clm_ClaimPaymentDiscrepancyResolution_Iam_Account",
                        column: x => x.ResolvedByAccountId,
                        principalSchema: "dbo",
                        principalTable: "Iam_Account",
                        principalColumn: "AccountId");
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM dbo.Clm_ClaimPaymentDiscrepancyResolution)
                    THROW 51000, 'Cannot downgrade after a payment discrepancy resolution has been recorded.', 1;
                """);

            migrationBuilder.DropTable(
                name: "Clm_ClaimPaymentDiscrepancyResolution",
                schema: "dbo");
        }
    }
}
