using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Doc.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class AddDocumentRequests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Doc_DocumentRequest",
                schema: "dbo",
                columns: table => new
                {
                    OwnerTenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    State = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedByAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CancelledAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    CancelledByAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CancellationReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Doc_DocumentRequest", x => new { x.OwnerTenantId, x.CaseId, x.RequestId });
                    table.CheckConstraint("CK_Doc_DocumentRequest_CancelledAt_Utc", "DATEPART(tzoffset, [CancelledAt]) = 0");
                    table.CheckConstraint("CK_Doc_DocumentRequest_CreatedAt_Utc", "DATEPART(tzoffset, [CreatedAt]) = 0");
                    table.CheckConstraint("CK_Doc_DocumentRequest_State", "([State] = 'Open' AND [CancelledAt] IS NULL) OR ([State] = 'Cancelled' AND [CancelledAt] IS NOT NULL AND [CancellationReason] IS NOT NULL)");
                });

            migrationBuilder.CreateTable(
                name: "Doc_DocumentRequestItem",
                schema: "dbo",
                columns: table => new
                {
                    OwnerTenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Position = table.Column<int>(type: "int", nullable: false),
                    Description = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Category = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: true),
                    RecipientPartyId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Doc_DocumentRequestItem", x => new { x.OwnerTenantId, x.CaseId, x.RequestId, x.ItemId });
                    table.ForeignKey(
                        name: "FK_Doc_DocumentRequestItem_Doc_DocumentRequest_OwnerTenantId_CaseId_RequestId",
                        columns: x => new { x.OwnerTenantId, x.CaseId, x.RequestId },
                        principalSchema: "dbo",
                        principalTable: "Doc_DocumentRequest",
                        principalColumns: new[] { "OwnerTenantId", "CaseId", "RequestId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Doc_DocumentRequest_OwnerTenantId_CaseId_CreatedAt",
                schema: "dbo",
                table: "Doc_DocumentRequest",
                columns: new[] { "OwnerTenantId", "CaseId", "CreatedAt" });

            // Accounts and cases belong to other modules, so the model does not know these keys.
            migrationBuilder.AddForeignKey(
                name: "FK_Doc_DocumentRequest_Case_CaseRecord_OwnerTenantId_CaseId",
                schema: "dbo",
                table: "Doc_DocumentRequest",
                columns: new[] { "OwnerTenantId", "CaseId" },
                principalSchema: "dbo",
                principalTable: "Case_CaseRecord",
                principalColumns: new[] { "OwnerTenantId", "CaseId" });
            migrationBuilder.AddForeignKey(
                name: "FK_Doc_DocumentRequest_Iam_Account_CreatedByAccountId",
                schema: "dbo",
                table: "Doc_DocumentRequest",
                columns: new[] { "CreatedByAccountId" },
                principalSchema: "dbo",
                principalTable: "Iam_Account",
                principalColumns: new[] { "AccountId" });
            migrationBuilder.AddForeignKey(
                name: "FK_Doc_DocumentRequest_Iam_Account_CancelledByAccountId",
                schema: "dbo",
                table: "Doc_DocumentRequest",
                columns: new[] { "CancelledByAccountId" },
                principalSchema: "dbo",
                principalTable: "Iam_Account",
                principalColumns: new[] { "AccountId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Doc_DocumentRequestItem",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "Doc_DocumentRequest",
                schema: "dbo");
        }
    }
}
