using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Clm.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class AddClaimObjections : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Clm_ClaimObjection",
                schema: "dbo",
                columns: table => new
                {
                    OwnerTenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReferralId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ObjectionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ResponseSequence = table.Column<int>(type: "int", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    CaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EvidenceDocumentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    EvidenceVersionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RecordedByAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Clm_ClaimObjection", x => new { x.OwnerTenantId, x.ReferralId, x.ObjectionId });
                    table.CheckConstraint("CK_Clm_ClaimObjection_EvidencePair", "([EvidenceDocumentId] IS NULL AND [EvidenceVersionId] IS NULL) OR ([EvidenceDocumentId] IS NOT NULL AND [EvidenceVersionId] IS NOT NULL)");
                    table.CheckConstraint("CK_Clm_ClaimObjection_Reason", "LEN([Reason]) > 0");
                    table.CheckConstraint("CK_Clm_ClaimObjection_RecordedAt_Utc", "DATEPART(tzoffset, [RecordedAt]) = 0");
                    table.CheckConstraint("CK_Clm_ClaimObjection_Response", "[ResponseSequence] = 2");
                    table.ForeignKey(
                        name: "FK_Clm_ClaimObjection_Clm_ClaimReviewEvent_OwnerTenantId_ReferralId_ResponseSequence",
                        columns: x => new { x.OwnerTenantId, x.ReferralId, x.ResponseSequence },
                        principalSchema: "dbo",
                        principalTable: "Clm_ClaimReviewEvent",
                        principalColumns: new[] { "OwnerTenantId", "ReferralId", "Sequence" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Clm_ClaimObjection_Doc_DocumentVersion",
                        columns: x => new { x.OwnerTenantId, x.CaseId, x.EvidenceDocumentId, x.EvidenceVersionId },
                        principalSchema: "dbo",
                        principalTable: "Doc_DocumentVersion",
                        principalColumns: new[] { "OwnerTenantId", "CaseId", "DocumentId", "VersionId" });
                    table.ForeignKey(
                        name: "FK_Clm_ClaimObjection_Iam_Account",
                        column: x => x.RecordedByAccountId,
                        principalSchema: "dbo",
                        principalTable: "Iam_Account",
                        principalColumn: "AccountId");
                });

            migrationBuilder.CreateIndex(
                name: "IX_Clm_ClaimObjection_OwnerTenantId_ReferralId_ResponseSequence",
                schema: "dbo",
                table: "Clm_ClaimObjection",
                columns: new[] { "OwnerTenantId", "ReferralId", "ResponseSequence" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM dbo.Clm_ClaimObjection)
                    THROW 51000, 'Cannot downgrade after a claim objection has been recorded.', 1;
                """);

            migrationBuilder.DropTable(
                name: "Clm_ClaimObjection",
                schema: "dbo");
        }
    }
}
