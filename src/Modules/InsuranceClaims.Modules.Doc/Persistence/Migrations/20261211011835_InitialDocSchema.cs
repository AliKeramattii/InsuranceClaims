using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Doc.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class InitialDocSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "dbo");

            migrationBuilder.CreateTable(
                name: "Doc_Document",
                schema: "dbo",
                columns: table => new
                {
                    OwnerTenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DocumentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DocumentCategory = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    CurrentVersionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Doc_Document", x => new { x.OwnerTenantId, x.CaseId, x.DocumentId });
                    table.CheckConstraint("CK_Doc_Document_CreatedAt_Utc", "DATEPART(tzoffset, [CreatedAt]) = 0");
                });

            migrationBuilder.CreateTable(
                name: "Doc_FileObject",
                schema: "dbo",
                columns: table => new
                {
                    OwnerTenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FileId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StorageRef = table.Column<string>(type: "varchar(256)", unicode: false, maxLength: 256, nullable: false, collation: "Latin1_General_100_BIN2"),
                    ByteLength = table.Column<long>(type: "bigint", nullable: true),
                    ValidatedMediaType = table.Column<string>(type: "varchar(127)", unicode: false, maxLength: 127, nullable: true),
                    ContentSha256 = table.Column<byte[]>(type: "binary(32)", fixedLength: true, maxLength: 32, nullable: true),
                    InspectionEvidenceRef = table.Column<string>(type: "varchar(256)", unicode: false, maxLength: 256, nullable: true),
                    AvailabilityState = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Doc_FileObject", x => new { x.OwnerTenantId, x.CaseId, x.FileId });
                    table.CheckConstraint("CK_Doc_FileObject_AvailableIsInspected", "[AvailabilityState] <> 'Available' OR ([ByteLength] IS NOT NULL AND [ValidatedMediaType] IS NOT NULL AND [ContentSha256] IS NOT NULL AND [InspectionEvidenceRef] IS NOT NULL)");
                    table.CheckConstraint("CK_Doc_FileObject_CreatedAt_Utc", "DATEPART(tzoffset, [CreatedAt]) = 0");
                    table.CheckConstraint("CK_Doc_FileObject_Length", "[ByteLength] IS NULL OR [ByteLength] >= 0");
                    table.CheckConstraint("CK_Doc_FileObject_State", "[AvailabilityState] IN ('Reserved','Inspecting','Available','Quarantined','Missing','Failed')");
                });

            migrationBuilder.CreateTable(
                name: "Doc_DocumentVersion",
                schema: "dbo",
                columns: table => new
                {
                    OwnerTenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DocumentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    VersionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PriorVersionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    FileId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    VersionDisposition = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    DisplayName = table.Column<string>(type: "nvarchar(260)", maxLength: 260, nullable: true),
                    CreatedByAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Doc_DocumentVersion", x => new { x.OwnerTenantId, x.CaseId, x.DocumentId, x.VersionId });
                    table.CheckConstraint("CK_Doc_DocumentVersion_CreatedAt_Utc", "DATEPART(tzoffset, [CreatedAt]) = 0");
                    table.CheckConstraint("CK_Doc_DocumentVersion_Disposition", "[VersionDisposition] IN ('Current','Historical','Voided')");
                    table.ForeignKey(
                        name: "FK_Doc_DocumentVersion_Doc_DocumentVersion_OwnerTenantId_CaseId_DocumentId_PriorVersionId",
                        columns: x => new { x.OwnerTenantId, x.CaseId, x.DocumentId, x.PriorVersionId },
                        principalSchema: "dbo",
                        principalTable: "Doc_DocumentVersion",
                        principalColumns: new[] { "OwnerTenantId", "CaseId", "DocumentId", "VersionId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Doc_DocumentVersion_Doc_Document_OwnerTenantId_CaseId_DocumentId",
                        columns: x => new { x.OwnerTenantId, x.CaseId, x.DocumentId },
                        principalSchema: "dbo",
                        principalTable: "Doc_Document",
                        principalColumns: new[] { "OwnerTenantId", "CaseId", "DocumentId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Doc_DocumentVersion_Doc_FileObject_OwnerTenantId_CaseId_FileId",
                        columns: x => new { x.OwnerTenantId, x.CaseId, x.FileId },
                        principalSchema: "dbo",
                        principalTable: "Doc_FileObject",
                        principalColumns: new[] { "OwnerTenantId", "CaseId", "FileId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Doc_DocumentVersion_OwnerTenantId_CaseId_DocumentId_PriorVersionId",
                schema: "dbo",
                table: "Doc_DocumentVersion",
                columns: new[] { "OwnerTenantId", "CaseId", "DocumentId", "PriorVersionId" });

            migrationBuilder.CreateIndex(
                name: "IX_Doc_DocumentVersion_OwnerTenantId_CaseId_FileId",
                schema: "dbo",
                table: "Doc_DocumentVersion",
                columns: new[] { "OwnerTenantId", "CaseId", "FileId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Doc_FileObject_StorageRef",
                schema: "dbo",
                table: "Doc_FileObject",
                column: "StorageRef",
                unique: true);

            // The current version must be a version of this very document.
            migrationBuilder.AddForeignKey(
                name: "FK_Doc_Document_CurrentVersion",
                schema: "dbo",
                table: "Doc_Document",
                columns: new[] { "OwnerTenantId", "CaseId", "DocumentId", "CurrentVersionId" },
                principalSchema: "dbo",
                principalTable: "Doc_DocumentVersion",
                principalColumns: new[] { "OwnerTenantId", "CaseId", "DocumentId", "VersionId" });

            // Cross-module references follow the approved dependency matrix (DOC may depend on IAM and CASE).
            migrationBuilder.AddForeignKey(
                name: "FK_Doc_Document_Case_CaseRecord_OwnerTenantId_CaseId",
                schema: "dbo",
                table: "Doc_Document",
                columns: new[] { "OwnerTenantId", "CaseId" },
                principalSchema: "dbo",
                principalTable: "Case_CaseRecord",
                principalColumns: new[] { "OwnerTenantId", "CaseId" });

            migrationBuilder.AddForeignKey(
                name: "FK_Doc_FileObject_Case_CaseRecord_OwnerTenantId_CaseId",
                schema: "dbo",
                table: "Doc_FileObject",
                columns: new[] { "OwnerTenantId", "CaseId" },
                principalSchema: "dbo",
                principalTable: "Case_CaseRecord",
                principalColumns: new[] { "OwnerTenantId", "CaseId" });

            migrationBuilder.AddForeignKey(
                name: "FK_Doc_DocumentVersion_Iam_Account_CreatedByAccountId",
                schema: "dbo",
                table: "Doc_DocumentVersion",
                columns: new[] { "CreatedByAccountId" },
                principalSchema: "dbo",
                principalTable: "Iam_Account",
                principalColumns: new[] { "AccountId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Break the cycle between document and version before dropping either table.
            migrationBuilder.DropForeignKey(
                name: "FK_Doc_Document_CurrentVersion",
                schema: "dbo",
                table: "Doc_Document");

            migrationBuilder.DropTable(
                name: "Doc_DocumentVersion",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "Doc_Document",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "Doc_FileObject",
                schema: "dbo");
        }
    }
}
