using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Clm.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class AddClaimDispositions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Clm_ClaimDisposition",
                schema: "dbo",
                columns: table => new
                {
                    OwnerTenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ClaimVersionNumber = table.Column<int>(type: "int", nullable: false),
                    Outcome = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    EvidenceDocumentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EvidenceVersionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ActorAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Clm_ClaimDisposition", x => new { x.OwnerTenantId, x.CaseId, x.RequestId, x.ClaimVersionNumber });
                    table.CheckConstraint("CK_Clm_ClaimDisposition_Outcome", "[Outcome] IN ('Settled', 'ZeroApproved', 'FinalRejectionResolved')");
                    table.CheckConstraint("CK_Clm_ClaimDisposition_Reason", "LEN([Reason]) > 0");
                    table.CheckConstraint("CK_Clm_ClaimDisposition_RecordedAt_Utc", "DATEPART(tzoffset, [RecordedAt]) = 0");
                    table.ForeignKey(
                        name: "FK_Clm_ClaimDisposition_Clm_ClaimVersion_OwnerTenantId_CaseId_RequestId_ClaimVersionNumber",
                        columns: x => new { x.OwnerTenantId, x.CaseId, x.RequestId, x.ClaimVersionNumber },
                        principalSchema: "dbo",
                        principalTable: "Clm_ClaimVersion",
                        principalColumns: new[] { "OwnerTenantId", "CaseId", "RequestId", "VersionNumber" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Clm_ClaimDisposition_Doc_DocumentVersion",
                        columns: x => new { x.OwnerTenantId, x.CaseId, x.EvidenceDocumentId, x.EvidenceVersionId },
                        principalSchema: "dbo",
                        principalTable: "Doc_DocumentVersion",
                        principalColumns: new[] { "OwnerTenantId", "CaseId", "DocumentId", "VersionId" });
                    table.ForeignKey(
                        name: "FK_Clm_ClaimDisposition_Iam_Account",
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
                IF EXISTS (SELECT 1 FROM dbo.Clm_ClaimDisposition)
                    THROW 51000, 'Cannot downgrade after a claim disposition has been recorded.', 1;
                """);

            migrationBuilder.DropTable(
                name: "Clm_ClaimDisposition",
                schema: "dbo");
        }
    }
}
