using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Asm.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class AddBodilyEvents : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Asm_BodilyEvent",
                schema: "dbo",
                columns: table => new
                {
                    OwnerTenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Sequence = table.Column<int>(type: "int", nullable: false),
                    RoundId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Action = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    State = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    ActorId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AssessorId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    EvidenceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EvidenceVersionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AuthorityId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReportVersion = table.Column<int>(type: "int", nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.ForeignKey(name: "FK_Asm_BodilyEvent_Case", columns: x => new { x.OwnerTenantId, x.CaseId },
                        principalSchema: "dbo", principalTable: "Case_CaseRecord", principalColumns: new[] { "OwnerTenantId", "CaseId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(name: "FK_Asm_BodilyEvent_Actor", column: x => x.ActorId,
                        principalSchema: "dbo", principalTable: "Iam_Account", principalColumn: "AccountId",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(name: "FK_Asm_BodilyEvent_Assessor", column: x => x.AssessorId,
                        principalSchema: "dbo", principalTable: "Iam_Account", principalColumn: "AccountId",
                        onDelete: ReferentialAction.Restrict);
                    table.PrimaryKey("PK_Asm_BodilyEvent", x => new { x.OwnerTenantId, x.CaseId, x.Sequence });
                    table.CheckConstraint("CK_Asm_BodilyEvent_RecordedAt_Utc", "DATEPART(tzoffset, [RecordedAt]) = 0");
                    table.CheckConstraint("CK_Asm_BodilyEvent_State", "[Sequence] > 0 AND [ReportVersion] >= 0 AND\n(([State] IN ('Offered','Revoked','Terminated','Declined') AND [AssessorId] IS NULL)\nOR ([State] IN ('Assigned','InProgress','AwaitingDocuments','Submitted','CorrectionRequested','Approved')\n    AND [AssessorId] IS NOT NULL))");
                });

            migrationBuilder.CreateIndex(
                name: "IX_Asm_BodilyEvent_OwnerTenantId_AuthorityId",
                schema: "dbo",
                table: "Asm_BodilyEvent",
                columns: new[] { "OwnerTenantId", "AuthorityId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Asm_BodilyEvent",
                schema: "dbo");
        }
    }
}
