using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Doc.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class AddDocumentRequestItemReviews : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Doc_DocumentRequestItemReview",
                schema: "dbo",
                columns: table => new
                {
                    OwnerTenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Sequence = table.Column<int>(type: "int", nullable: false),
                    DocumentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    VersionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Outcome = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    ReviewedByAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReviewedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Doc_DocumentRequestItemReview", x => new { x.OwnerTenantId, x.CaseId, x.RequestId, x.ItemId, x.Sequence });
                    table.CheckConstraint("CK_Doc_DocumentRequestItemReview_Outcome", "[Outcome] IN ('Accepted','CorrectionRequired','Rejected')");
                    table.CheckConstraint("CK_Doc_DocumentRequestItemReview_Reason", "LEN([Reason]) > 0");
                    table.CheckConstraint("CK_Doc_DocumentRequestItemReview_ReviewedAt_Utc", "DATEPART(tzoffset, [ReviewedAt]) = 0");
                    table.CheckConstraint("CK_Doc_DocumentRequestItemReview_Sequence", "[Sequence] > 0");
                    table.ForeignKey(
                        name: "FK_Doc_DocumentRequestItemReview_Doc_DocumentRequestItem_OwnerTenantId_CaseId_RequestId_ItemId",
                        columns: x => new { x.OwnerTenantId, x.CaseId, x.RequestId, x.ItemId },
                        principalSchema: "dbo",
                        principalTable: "Doc_DocumentRequestItem",
                        principalColumns: new[] { "OwnerTenantId", "CaseId", "RequestId", "ItemId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Doc_DocumentRequestItemReview_Doc_DocumentVersion_OwnerTenantId_CaseId_DocumentId_VersionId",
                        columns: x => new { x.OwnerTenantId, x.CaseId, x.DocumentId, x.VersionId },
                        principalSchema: "dbo",
                        principalTable: "Doc_DocumentVersion",
                        principalColumns: new[] { "OwnerTenantId", "CaseId", "DocumentId", "VersionId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Doc_DocumentRequestItemReview_Iam_Account",
                        column: x => x.ReviewedByAccountId,
                        principalSchema: "dbo",
                        principalTable: "Iam_Account",
                        principalColumn: "AccountId");
                });

            migrationBuilder.CreateIndex(
                name: "IX_Doc_DocumentRequestItemReview_OwnerTenantId_CaseId_DocumentId_VersionId",
                schema: "dbo",
                table: "Doc_DocumentRequestItemReview",
                columns: new[] { "OwnerTenantId", "CaseId", "DocumentId", "VersionId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM dbo.Doc_DocumentRequestItemReview)
                    THROW 51000, 'Cannot downgrade after a document request item has been reviewed.', 1;
                """);

            migrationBuilder.DropTable(
                name: "Doc_DocumentRequestItemReview",
                schema: "dbo");
        }
    }
}
