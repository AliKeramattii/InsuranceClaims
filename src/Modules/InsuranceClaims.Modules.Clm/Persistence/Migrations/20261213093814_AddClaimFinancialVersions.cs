using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Clm.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class AddClaimFinancialVersions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Clm_ClaimAmountDecision",
                schema: "dbo",
                columns: table => new
                {
                    OwnerTenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    VersionNumber = table.Column<int>(type: "int", nullable: false),
                    ClaimVersionNumber = table.Column<int>(type: "int", nullable: false),
                    AmountRials = table.Column<decimal>(type: "decimal(19,0)", precision: 19, scale: 0, nullable: false),
                    RecordedByAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Clm_ClaimAmountDecision", x => new { x.OwnerTenantId, x.CaseId, x.RequestId, x.VersionNumber });
                    table.CheckConstraint("CK_Clm_ClaimAmountDecision_Amount", "[AmountRials] >= 0");
                    table.CheckConstraint("CK_Clm_ClaimAmountDecision_RecordedAt_Utc", "DATEPART(tzoffset, [RecordedAt]) = 0");
                    table.CheckConstraint("CK_Clm_ClaimAmountDecision_Version", "[VersionNumber] > 0");
                    table.ForeignKey(
                        name: "FK_Clm_ClaimAmountDecision_Clm_ClaimVersion_OwnerTenantId_CaseId_RequestId_ClaimVersionNumber",
                        columns: x => new { x.OwnerTenantId, x.CaseId, x.RequestId, x.ClaimVersionNumber },
                        principalSchema: "dbo",
                        principalTable: "Clm_ClaimVersion",
                        principalColumns: new[] { "OwnerTenantId", "CaseId", "RequestId", "VersionNumber" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Clm_ClaimPayment",
                schema: "dbo",
                columns: table => new
                {
                    OwnerTenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PaymentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PayerOrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RecordingOrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    VerifiedExternalReferenceKey = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Clm_ClaimPayment", x => new { x.OwnerTenantId, x.CaseId, x.RequestId, x.PaymentId });
                    table.ForeignKey(
                        name: "FK_Clm_ClaimPayment_Clm_ClaimRequest_OwnerTenantId_CaseId_RequestId",
                        columns: x => new { x.OwnerTenantId, x.CaseId, x.RequestId },
                        principalSchema: "dbo",
                        principalTable: "Clm_ClaimRequest",
                        principalColumns: new[] { "OwnerTenantId", "CaseId", "RequestId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Clm_ClaimPaymentVersion",
                schema: "dbo",
                columns: table => new
                {
                    OwnerTenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PaymentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    VersionNumber = table.Column<int>(type: "int", nullable: false),
                    AmountDecisionVersionNumber = table.Column<int>(type: "int", nullable: true),
                    RecipientPartyId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ReceiptDocumentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ReceiptVersionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    AmountRials = table.Column<decimal>(type: "decimal(19,0)", precision: 19, scale: 0, nullable: false),
                    PaymentDate = table.Column<DateOnly>(type: "date", nullable: false),
                    State = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    RecordedByAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Clm_ClaimPaymentVersion", x => new { x.OwnerTenantId, x.CaseId, x.RequestId, x.PaymentId, x.VersionNumber });
                    table.CheckConstraint("CK_Clm_ClaimPaymentVersion_Amount", "[AmountRials] > 0");
                    table.CheckConstraint("CK_Clm_ClaimPaymentVersion_Number", "[VersionNumber] > 0");
                    table.CheckConstraint("CK_Clm_ClaimPaymentVersion_Receipt", "([ReceiptDocumentId] IS NULL AND [ReceiptVersionId] IS NULL)\nOR ([ReceiptDocumentId] IS NOT NULL AND [ReceiptVersionId] IS NOT NULL)");
                    table.CheckConstraint("CK_Clm_ClaimPaymentVersion_RecordedAt_Utc", "DATEPART(tzoffset, [RecordedAt]) = 0");
                    table.CheckConstraint("CK_Clm_ClaimPaymentVersion_State", "[State] IN ('Valid','SuspectedDuplicate','Discrepancy','Voided')");
                    table.CheckConstraint("CK_Clm_ClaimPaymentVersion_ValidEvidence", "[State] <> 'Valid' OR ([AmountDecisionVersionNumber] IS NOT NULL\n    AND [RecipientPartyId] IS NOT NULL AND [ReceiptVersionId] IS NOT NULL)");
                    table.CheckConstraint("CK_Clm_ClaimPaymentVersion_VoidReason", "[State] <> 'Voided' OR ([Reason] IS NOT NULL AND LEN([Reason]) > 0)");
                    table.ForeignKey(
                        name: "FK_Clm_ClaimPaymentVersion_Clm_ClaimAmountDecision_OwnerTenantId_CaseId_RequestId_AmountDecisionVersionNumber",
                        columns: x => new { x.OwnerTenantId, x.CaseId, x.RequestId, x.AmountDecisionVersionNumber },
                        principalSchema: "dbo",
                        principalTable: "Clm_ClaimAmountDecision",
                        principalColumns: new[] { "OwnerTenantId", "CaseId", "RequestId", "VersionNumber" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Clm_ClaimPaymentVersion_Clm_ClaimPayment_OwnerTenantId_CaseId_RequestId_PaymentId",
                        columns: x => new { x.OwnerTenantId, x.CaseId, x.RequestId, x.PaymentId },
                        principalSchema: "dbo",
                        principalTable: "Clm_ClaimPayment",
                        principalColumns: new[] { "OwnerTenantId", "CaseId", "RequestId", "PaymentId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Clm_ClaimAmountDecision_OwnerTenantId_CaseId_RequestId_ClaimVersionNumber",
                schema: "dbo",
                table: "Clm_ClaimAmountDecision",
                columns: new[] { "OwnerTenantId", "CaseId", "RequestId", "ClaimVersionNumber" });

            migrationBuilder.CreateIndex(
                name: "UX_Clm_ClaimPayment_VerifiedReference",
                schema: "dbo",
                table: "Clm_ClaimPayment",
                columns: new[] { "PayerOrganizationId", "VerifiedExternalReferenceKey" },
                unique: true,
                filter: "[VerifiedExternalReferenceKey] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Clm_ClaimPaymentVersion_OwnerTenantId_CaseId_RequestId_AmountDecisionVersionNumber",
                schema: "dbo",
                table: "Clm_ClaimPaymentVersion",
                columns: new[] { "OwnerTenantId", "CaseId", "RequestId", "AmountDecisionVersionNumber" });

            migrationBuilder.AddForeignKey(
                name: "FK_Clm_ClaimAmountDecision_Iam_Account_RecordedByAccountId",
                schema: "dbo",
                table: "Clm_ClaimAmountDecision",
                column: "RecordedByAccountId",
                principalSchema: "dbo",
                principalTable: "Iam_Account",
                principalColumn: "AccountId");

            migrationBuilder.AddForeignKey(
                name: "FK_Clm_ClaimPayment_Org_Organization_PayerOrganizationId",
                schema: "dbo",
                table: "Clm_ClaimPayment",
                column: "PayerOrganizationId",
                principalSchema: "dbo",
                principalTable: "Org_Organization",
                principalColumn: "OrganizationId");

            migrationBuilder.AddForeignKey(
                name: "FK_Clm_ClaimPayment_Org_Organization_RecordingOrganizationId",
                schema: "dbo",
                table: "Clm_ClaimPayment",
                column: "RecordingOrganizationId",
                principalSchema: "dbo",
                principalTable: "Org_Organization",
                principalColumn: "OrganizationId");

            migrationBuilder.AddForeignKey(
                name: "FK_Clm_ClaimPaymentVersion_Doc_DocumentVersion_ReceiptVersionId",
                schema: "dbo",
                table: "Clm_ClaimPaymentVersion",
                columns: new[] { "OwnerTenantId", "CaseId", "ReceiptDocumentId", "ReceiptVersionId" },
                principalSchema: "dbo",
                principalTable: "Doc_DocumentVersion",
                principalColumns: new[] { "OwnerTenantId", "CaseId", "DocumentId", "VersionId" });

            migrationBuilder.AddForeignKey(
                name: "FK_Clm_ClaimPaymentVersion_Case_CaseParty_RecipientPartyId",
                schema: "dbo",
                table: "Clm_ClaimPaymentVersion",
                columns: new[] { "OwnerTenantId", "CaseId", "RecipientPartyId" },
                principalSchema: "dbo",
                principalTable: "Case_CaseParty",
                principalColumns: new[] { "OwnerTenantId", "CaseId", "PartyId" });

            migrationBuilder.AddForeignKey(
                name: "FK_Clm_ClaimPaymentVersion_Iam_Account_RecordedByAccountId",
                schema: "dbo",
                table: "Clm_ClaimPaymentVersion",
                column: "RecordedByAccountId",
                principalSchema: "dbo",
                principalTable: "Iam_Account",
                principalColumn: "AccountId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Clm_ClaimPaymentVersion",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "Clm_ClaimAmountDecision",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "Clm_ClaimPayment",
                schema: "dbo");
        }
    }
}
