using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Doc.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class AddDocumentRequestSubmissions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Doc_DocumentRequestSubmission",
                schema: "dbo",
                columns: table => new
                {
                    OwnerTenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Sequence = table.Column<int>(type: "int", nullable: false),
                    RecipientPartyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    GrantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DocumentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    VersionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SubmittedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Doc_DocumentRequestSubmission", x => new { x.OwnerTenantId, x.CaseId, x.RequestId, x.ItemId, x.Sequence });
                    table.CheckConstraint("CK_Doc_DocumentRequestSubmission_Sequence", "[Sequence] > 0");
                    table.CheckConstraint("CK_Doc_DocumentRequestSubmission_SubmittedAt_Utc", "DATEPART(tzoffset, [SubmittedAt]) = 0");
                    table.ForeignKey(
                        name: "FK_Doc_DocumentRequestSubmission_Doc_DocumentRequestItem_OwnerTenantId_CaseId_RequestId_ItemId",
                        columns: x => new { x.OwnerTenantId, x.CaseId, x.RequestId, x.ItemId },
                        principalSchema: "dbo",
                        principalTable: "Doc_DocumentRequestItem",
                        principalColumns: new[] { "OwnerTenantId", "CaseId", "RequestId", "ItemId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Doc_DocumentRequestSubmission_Doc_DocumentVersion_OwnerTenantId_CaseId_DocumentId_VersionId",
                        columns: x => new { x.OwnerTenantId, x.CaseId, x.DocumentId, x.VersionId },
                        principalSchema: "dbo",
                        principalTable: "Doc_DocumentVersion",
                        principalColumns: new[] { "OwnerTenantId", "CaseId", "DocumentId", "VersionId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddForeignKey(
                name: "FK_Doc_DocumentRequestSubmission_Case_PersonalCaseGrant",
                schema: "dbo",
                table: "Doc_DocumentRequestSubmission",
                columns: new[] { "OwnerTenantId", "CaseId", "GrantId" },
                principalSchema: "dbo",
                principalTable: "Case_PersonalCaseGrant",
                principalColumns: new[] { "OwnerTenantId", "CaseId", "GrantId" });

            migrationBuilder.CreateIndex(
                name: "IX_Doc_DocumentRequestSubmission_OwnerTenantId_CaseId_DocumentId_VersionId",
                schema: "dbo",
                table: "Doc_DocumentRequestSubmission",
                columns: new[] { "OwnerTenantId", "CaseId", "DocumentId", "VersionId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Doc_DocumentRequestSubmission",
                schema: "dbo");
        }
    }
}
