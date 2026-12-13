using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Clm.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class AddClaimObjectionReviews : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Clm_ClaimObjectionReview",
                schema: "dbo",
                columns: table => new
                {
                    OwnerTenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReferralId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ObjectionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Sequence = table.Column<int>(type: "int", nullable: false),
                    CaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    State = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    EvidenceDocumentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    EvidenceVersionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ActorAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Clm_ClaimObjectionReview", x => new { x.OwnerTenantId, x.ReferralId, x.ObjectionId, x.Sequence });
                    table.CheckConstraint("CK_Clm_ClaimObjectionReview_Determination", "([State] = 'UnderReview' AND [EvidenceDocumentId] IS NULL AND [EvidenceVersionId] IS NULL) OR ([State] IN ('ValidOpen', 'Invalid', 'Resolved') AND [EvidenceDocumentId] IS NOT NULL AND [EvidenceVersionId] IS NOT NULL)");
                    table.CheckConstraint("CK_Clm_ClaimObjectionReview_Reason", "LEN([Reason]) > 0");
                    table.CheckConstraint("CK_Clm_ClaimObjectionReview_RecordedAt_Utc", "DATEPART(tzoffset, [RecordedAt]) = 0");
                    table.CheckConstraint("CK_Clm_ClaimObjectionReview_Sequence", "[Sequence] > 0");
                    table.ForeignKey(
                        name: "FK_Clm_ClaimObjectionReview_Clm_ClaimObjection_OwnerTenantId_ReferralId_ObjectionId",
                        columns: x => new { x.OwnerTenantId, x.ReferralId, x.ObjectionId },
                        principalSchema: "dbo",
                        principalTable: "Clm_ClaimObjection",
                        principalColumns: new[] { "OwnerTenantId", "ReferralId", "ObjectionId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Clm_ClaimObjectionReview_Doc_DocumentVersion",
                        columns: x => new { x.OwnerTenantId, x.CaseId, x.EvidenceDocumentId, x.EvidenceVersionId },
                        principalSchema: "dbo",
                        principalTable: "Doc_DocumentVersion",
                        principalColumns: new[] { "OwnerTenantId", "CaseId", "DocumentId", "VersionId" });
                    table.ForeignKey(
                        name: "FK_Clm_ClaimObjectionReview_Iam_Account",
                        column: x => x.ActorAccountId,
                        principalSchema: "dbo",
                        principalTable: "Iam_Account",
                        principalColumn: "AccountId");
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM dbo.Clm_ClaimObjectionReview)
                    THROW 51000, 'Cannot downgrade after a claim objection has been reviewed.', 1;
                """);

            migrationBuilder.DropTable(
                name: "Clm_ClaimObjectionReview",
                schema: "dbo");
        }
    }
}
