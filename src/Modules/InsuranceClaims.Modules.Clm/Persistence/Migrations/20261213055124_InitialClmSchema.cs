using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Clm.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class InitialClmSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "dbo");

            migrationBuilder.CreateTable(
                name: "Clm_ClaimRequest",
                schema: "dbo",
                columns: table => new
                {
                    OwnerTenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    State = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Clm_ClaimRequest", x => new { x.OwnerTenantId, x.CaseId, x.RequestId });
                    table.CheckConstraint("CK_Clm_ClaimRequest_CreatedAt_Utc", "DATEPART(tzoffset, [CreatedAt]) = 0");
                    table.CheckConstraint("CK_Clm_ClaimRequest_State", "[State] = 'Draft'");
                    table.CheckConstraint("CK_Clm_ClaimRequest_UpdatedAt_Utc", "DATEPART(tzoffset, [UpdatedAt]) = 0");
                    table.ForeignKey(
                        name: "FK_Clm_ClaimRequest_Case_CaseRecord",
                        columns: x => new { x.OwnerTenantId, x.CaseId },
                        principalSchema: "dbo",
                        principalTable: "Case_CaseRecord",
                        principalColumns: new[] { "OwnerTenantId", "CaseId" },
                        onDelete: ReferentialAction.NoAction);
                });

            migrationBuilder.CreateTable(
                name: "Clm_ClaimVersion",
                schema: "dbo",
                columns: table => new
                {
                    OwnerTenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    VersionNumber = table.Column<int>(type: "int", nullable: false),
                    ClaimKind = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: true),
                    RecipientPartyId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    AssessmentAssignmentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    AssessmentReportVersion = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Clm_ClaimVersion", x => new { x.OwnerTenantId, x.CaseId, x.RequestId, x.VersionNumber });
                    table.CheckConstraint("CK_Clm_ClaimVersion_Kind", "[ClaimKind] IN ('Financial','Bodily')");
                    table.CheckConstraint("CK_Clm_ClaimVersion_Number", "[VersionNumber] > 0");
                    table.CheckConstraint("CK_Clm_ClaimVersion_ReportReference", "([AssessmentAssignmentId] IS NULL AND [AssessmentReportVersion] IS NULL)\nOR ([AssessmentAssignmentId] IS NOT NULL AND [AssessmentReportVersion] IS NOT NULL\n    AND [AssessmentReportVersion] > 0 AND [ClaimKind] IS NOT NULL AND [ClaimKind] = 'Financial')");
                    table.ForeignKey(
                        name: "FK_Clm_ClaimVersion_Clm_ClaimRequest_OwnerTenantId_CaseId_RequestId",
                        columns: x => new { x.OwnerTenantId, x.CaseId, x.RequestId },
                        principalSchema: "dbo",
                        principalTable: "Clm_ClaimRequest",
                        principalColumns: new[] { "OwnerTenantId", "CaseId", "RequestId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Clm_ClaimVersion_Asm_ReportVersion",
                        columns: x => new { x.OwnerTenantId, x.CaseId, x.AssessmentAssignmentId, x.AssessmentReportVersion },
                        principalSchema: "dbo",
                        principalTable: "Asm_ReportVersion",
                        principalColumns: new[] { "OwnerTenantId", "CaseId", "AssignmentId", "VersionNumber" },
                        onDelete: ReferentialAction.NoAction);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Clm_ClaimRequest_OwnerTenantId_CaseId_CreatedAt_RequestId",
                schema: "dbo",
                table: "Clm_ClaimRequest",
                columns: new[] { "OwnerTenantId", "CaseId", "CreatedAt", "RequestId" },
                descending: new[] { false, false, true, false });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Clm_ClaimVersion",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "Clm_ClaimRequest",
                schema: "dbo");
        }
    }
}
