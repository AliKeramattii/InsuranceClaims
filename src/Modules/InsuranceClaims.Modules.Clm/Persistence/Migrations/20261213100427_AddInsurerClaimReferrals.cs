using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Clm.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class AddInsurerClaimReferrals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Clm_ClaimReferral",
                schema: "dbo",
                columns: table => new
                {
                    ReferralId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OwnerTenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ClaimVersionNumber = table.Column<int>(type: "int", nullable: false),
                    InsurerOrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RelationshipId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RelationshipProposalVersionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CoverageEvidenceDocumentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CoverageEvidenceVersionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SubmittedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Clm_ClaimReferral", x => x.ReferralId);
                    table.CheckConstraint("CK_Clm_ClaimReferral_SubmittedAt_Utc", "DATEPART(tzoffset, [SubmittedAt]) = 0");
                    table.ForeignKey(
                        name: "FK_Clm_ClaimReferral_Clm_ClaimVersion_OwnerTenantId_CaseId_RequestId_ClaimVersionNumber",
                        columns: x => new { x.OwnerTenantId, x.CaseId, x.RequestId, x.ClaimVersionNumber },
                        principalSchema: "dbo",
                        principalTable: "Clm_ClaimVersion",
                        principalColumns: new[] { "OwnerTenantId", "CaseId", "RequestId", "VersionNumber" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Clm_ClaimReferral_Org_Organization_Insurer",
                        column: x => x.InsurerOrganizationId,
                        principalSchema: "dbo",
                        principalTable: "Org_Organization",
                        principalColumn: "OrganizationId");
                    table.ForeignKey(
                        name: "FK_Clm_ClaimReferral_Org_OrganizationRelationship",
                        column: x => x.RelationshipId,
                        principalSchema: "dbo",
                        principalTable: "Org_OrganizationRelationship",
                        principalColumn: "OrganizationRelationshipId");
                    table.ForeignKey(
                        name: "FK_Clm_ClaimReferral_Doc_DocumentVersion_CoverageEvidence",
                        columns: x => new { x.OwnerTenantId, x.CaseId, x.CoverageEvidenceDocumentId, x.CoverageEvidenceVersionId },
                        principalSchema: "dbo",
                        principalTable: "Doc_DocumentVersion",
                        principalColumns: new[] { "OwnerTenantId", "CaseId", "DocumentId", "VersionId" });
                });

            migrationBuilder.CreateIndex(
                name: "IX_Clm_ClaimReferral_InsurerOrganizationId_SubmittedAt_ReferralId",
                schema: "dbo",
                table: "Clm_ClaimReferral",
                columns: new[] { "InsurerOrganizationId", "SubmittedAt", "ReferralId" },
                descending: new[] { false, true, false });

            migrationBuilder.CreateIndex(
                name: "IX_Clm_ClaimReferral_OwnerTenantId_CaseId_RequestId_ClaimVersionNumber",
                schema: "dbo",
                table: "Clm_ClaimReferral",
                columns: new[] { "OwnerTenantId", "CaseId", "RequestId", "ClaimVersionNumber" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Clm_ClaimReferral",
                schema: "dbo");
        }
    }
}
