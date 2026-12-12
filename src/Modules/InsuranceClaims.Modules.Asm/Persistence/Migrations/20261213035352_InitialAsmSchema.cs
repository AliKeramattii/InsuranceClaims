using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Asm.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class InitialAsmSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "dbo");

            migrationBuilder.CreateTable(
                name: "Asm_AssessmentOffer",
                schema: "dbo",
                columns: table => new
                {
                    OwnerTenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OfferId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    State = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedByAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RevokedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    RevokedByAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RevocationReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Asm_AssessmentOffer", x => new { x.OwnerTenantId, x.CaseId, x.OfferId });
                    table.CheckConstraint("CK_Asm_AssessmentOffer_CreatedAt_Utc", "DATEPART(tzoffset, [CreatedAt]) = 0");
                    table.CheckConstraint("CK_Asm_AssessmentOffer_ExpiresAt_Utc", "DATEPART(tzoffset, [ExpiresAt]) = 0");
                    table.CheckConstraint("CK_Asm_AssessmentOffer_RevokedAt_Utc", "DATEPART(tzoffset, [RevokedAt]) = 0");
                    table.CheckConstraint("CK_Asm_AssessmentOffer_State", "[State] IN ('Open','Accepted','Revoked','Expired')");
                });

            migrationBuilder.CreateTable(
                name: "Asm_Assignment",
                schema: "dbo",
                columns: table => new
                {
                    OwnerTenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AssignmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OfferId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    State = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    AcceptedByAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AcceptedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RevokedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    RevokedByAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RevocationReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Asm_Assignment", x => new { x.OwnerTenantId, x.CaseId, x.AssignmentId });
                    table.CheckConstraint("CK_Asm_Assignment_AcceptedAt_Utc", "DATEPART(tzoffset, [AcceptedAt]) = 0");
                    table.CheckConstraint("CK_Asm_Assignment_RevokedAt_Utc", "DATEPART(tzoffset, [RevokedAt]) = 0");
                    table.CheckConstraint("CK_Asm_Assignment_State", "[State] IN ('Active','Submitted','Completed','Revoked')");
                    table.CheckConstraint("CK_Asm_Assignment_UpdatedAt_Utc", "DATEPART(tzoffset, [UpdatedAt]) = 0");
                    table.ForeignKey(
                        name: "FK_Asm_Assignment_Asm_AssessmentOffer_OwnerTenantId_CaseId_OfferId",
                        columns: x => new { x.OwnerTenantId, x.CaseId, x.OfferId },
                        principalSchema: "dbo",
                        principalTable: "Asm_AssessmentOffer",
                        principalColumns: new[] { "OwnerTenantId", "CaseId", "OfferId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Asm_ReportVersion",
                schema: "dbo",
                columns: table => new
                {
                    OwnerTenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AssignmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    VersionNumber = table.Column<int>(type: "int", nullable: false),
                    State = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    EstimatedFinancialAmountRials = table.Column<long>(type: "bigint", nullable: true),
                    Notes = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    SubmittedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    SubmittedByAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ReviewedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ReviewedByAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CorrectionReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Asm_ReportVersion", x => new { x.OwnerTenantId, x.CaseId, x.AssignmentId, x.VersionNumber });
                    table.CheckConstraint("CK_Asm_ReportVersion_Amount", "[EstimatedFinancialAmountRials] IS NULL OR [EstimatedFinancialAmountRials] >= 0");
                    table.CheckConstraint("CK_Asm_ReportVersion_CreatedAt_Utc", "DATEPART(tzoffset, [CreatedAt]) = 0");
                    table.CheckConstraint("CK_Asm_ReportVersion_ReviewedAt_Utc", "DATEPART(tzoffset, [ReviewedAt]) = 0");
                    table.CheckConstraint("CK_Asm_ReportVersion_State", "[State] IN ('Draft','Submitted','Approved','CorrectionRequested')");
                    table.CheckConstraint("CK_Asm_ReportVersion_SubmittedAt_Utc", "DATEPART(tzoffset, [SubmittedAt]) = 0");
                    table.ForeignKey(
                        name: "FK_Asm_ReportVersion_Asm_Assignment_OwnerTenantId_CaseId_AssignmentId",
                        columns: x => new { x.OwnerTenantId, x.CaseId, x.AssignmentId },
                        principalSchema: "dbo",
                        principalTable: "Asm_Assignment",
                        principalColumns: new[] { "OwnerTenantId", "CaseId", "AssignmentId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Asm_ReportAttachment",
                schema: "dbo",
                columns: table => new
                {
                    OwnerTenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AssignmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    VersionNumber = table.Column<int>(type: "int", nullable: false),
                    DocumentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Asm_ReportAttachment", x => new { x.OwnerTenantId, x.CaseId, x.AssignmentId, x.VersionNumber, x.DocumentId });
                    table.ForeignKey(
                        name: "FK_Asm_ReportAttachment_Asm_ReportVersion_OwnerTenantId_CaseId_AssignmentId_VersionNumber",
                        columns: x => new { x.OwnerTenantId, x.CaseId, x.AssignmentId, x.VersionNumber },
                        principalSchema: "dbo",
                        principalTable: "Asm_ReportVersion",
                        principalColumns: new[] { "OwnerTenantId", "CaseId", "AssignmentId", "VersionNumber" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "UX_Asm_AssessmentOffer_OpenPerCase",
                schema: "dbo",
                table: "Asm_AssessmentOffer",
                columns: new[] { "OwnerTenantId", "CaseId" },
                unique: true,
                filter: "[State] = 'Open'");

            migrationBuilder.CreateIndex(
                name: "IX_Asm_Assignment_OwnerTenantId_CaseId_OfferId",
                schema: "dbo",
                table: "Asm_Assignment",
                columns: new[] { "OwnerTenantId", "CaseId", "OfferId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_Asm_Assignment_ActivePerCase",
                schema: "dbo",
                table: "Asm_Assignment",
                columns: new[] { "OwnerTenantId", "CaseId" },
                unique: true,
                filter: "[State] = 'Active'");

            // The case and the accounts belong to other modules, so the model does not know these keys.
            migrationBuilder.AddForeignKey(
                name: "FK_Asm_AssessmentOffer_Case_CaseRecord_OwnerTenantId_CaseId",
                schema: "dbo",
                table: "Asm_AssessmentOffer",
                columns: new[] { "OwnerTenantId", "CaseId" },
                principalSchema: "dbo",
                principalTable: "Case_CaseRecord",
                principalColumns: new[] { "OwnerTenantId", "CaseId" });

            migrationBuilder.AddForeignKey(
                name: "FK_Asm_AssessmentOffer_Iam_Account_CreatedByAccountId",
                schema: "dbo",
                table: "Asm_AssessmentOffer",
                column: "CreatedByAccountId",
                principalSchema: "dbo",
                principalTable: "Iam_Account",
                principalColumn: "AccountId");

            migrationBuilder.AddForeignKey(
                name: "FK_Asm_AssessmentOffer_Iam_Account_RevokedByAccountId",
                schema: "dbo",
                table: "Asm_AssessmentOffer",
                column: "RevokedByAccountId",
                principalSchema: "dbo",
                principalTable: "Iam_Account",
                principalColumn: "AccountId");

            migrationBuilder.AddForeignKey(
                name: "FK_Asm_Assignment_Iam_Account_AcceptedByAccountId",
                schema: "dbo",
                table: "Asm_Assignment",
                column: "AcceptedByAccountId",
                principalSchema: "dbo",
                principalTable: "Iam_Account",
                principalColumn: "AccountId");

            migrationBuilder.AddForeignKey(
                name: "FK_Asm_Assignment_Iam_Account_RevokedByAccountId",
                schema: "dbo",
                table: "Asm_Assignment",
                column: "RevokedByAccountId",
                principalSchema: "dbo",
                principalTable: "Iam_Account",
                principalColumn: "AccountId");

            migrationBuilder.AddForeignKey(
                name: "FK_Asm_ReportVersion_Iam_Account_SubmittedByAccountId",
                schema: "dbo",
                table: "Asm_ReportVersion",
                column: "SubmittedByAccountId",
                principalSchema: "dbo",
                principalTable: "Iam_Account",
                principalColumn: "AccountId");

            migrationBuilder.AddForeignKey(
                name: "FK_Asm_ReportVersion_Iam_Account_ReviewedByAccountId",
                schema: "dbo",
                table: "Asm_ReportVersion",
                column: "ReviewedByAccountId",
                principalSchema: "dbo",
                principalTable: "Iam_Account",
                principalColumn: "AccountId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Asm_ReportAttachment",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "Asm_ReportVersion",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "Asm_Assignment",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "Asm_AssessmentOffer",
                schema: "dbo");
        }
    }
}
