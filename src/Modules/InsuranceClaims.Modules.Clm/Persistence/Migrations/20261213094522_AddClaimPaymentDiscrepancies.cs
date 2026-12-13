using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Clm.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class AddClaimPaymentDiscrepancies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Clm_ClaimPaymentDiscrepancy",
                schema: "dbo",
                columns: table => new
                {
                    OwnerTenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PaymentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DiscrepancyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PaymentVersionNumber = table.Column<int>(type: "int", nullable: false),
                    State = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    ReportedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ReportedByAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReportingOrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Clm_ClaimPaymentDiscrepancy", x => new { x.OwnerTenantId, x.CaseId, x.RequestId, x.PaymentId, x.DiscrepancyId });
                    table.CheckConstraint("CK_Clm_ClaimPaymentDiscrepancy_Reason", "LEN([Reason]) > 0");
                    table.CheckConstraint("CK_Clm_ClaimPaymentDiscrepancy_ReportedAt_Utc", "DATEPART(tzoffset, [ReportedAt]) = 0");
                    table.CheckConstraint("CK_Clm_ClaimPaymentDiscrepancy_State", "[State] = 'Open'");
                    table.ForeignKey(
                        name: "FK_Clm_ClaimPaymentDiscrepancy_Clm_ClaimPaymentVersion_OwnerTenantId_CaseId_RequestId_PaymentId_PaymentVersionNumber",
                        columns: x => new { x.OwnerTenantId, x.CaseId, x.RequestId, x.PaymentId, x.PaymentVersionNumber },
                        principalSchema: "dbo",
                        principalTable: "Clm_ClaimPaymentVersion",
                        principalColumns: new[] { "OwnerTenantId", "CaseId", "RequestId", "PaymentId", "VersionNumber" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Clm_ClaimPaymentDiscrepancy_Iam_Account",
                        column: x => x.ReportedByAccountId,
                        principalSchema: "dbo",
                        principalTable: "Iam_Account",
                        principalColumn: "AccountId");
                    table.ForeignKey(
                        name: "FK_Clm_ClaimPaymentDiscrepancy_Org_Organization",
                        column: x => x.ReportingOrganizationId,
                        principalSchema: "dbo",
                        principalTable: "Org_Organization",
                        principalColumn: "OrganizationId");
                });

            migrationBuilder.CreateIndex(
                name: "IX_Clm_ClaimPaymentDiscrepancy_OwnerTenantId_CaseId_RequestId_PaymentId_PaymentVersionNumber",
                schema: "dbo",
                table: "Clm_ClaimPaymentDiscrepancy",
                columns: new[] { "OwnerTenantId", "CaseId", "RequestId", "PaymentId", "PaymentVersionNumber" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Clm_ClaimPaymentDiscrepancy",
                schema: "dbo");
        }
    }
}
