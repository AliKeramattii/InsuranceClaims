using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Case.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class AddCaseIntake : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Case_Intake",
                schema: "dbo",
                columns: table => new
                {
                    OwnerTenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    IntakeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SenderAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    InsurerOrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RelationshipId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ProposalVersionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    EvidenceId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    SubmissionKey = table.Column<string>(type: "varchar(128)", unicode: false, maxLength: 128, nullable: false, collation: "Latin1_General_100_BIN2"),
                    Original = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    SubmittedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    State = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    RegisteredCaseId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Case_Intake", x => new { x.OwnerTenantId, x.IntakeId });
                    table.ForeignKey(name: "FK_Case_Intake_Org_BrokerageTenant", column: x => x.OwnerTenantId,
                        principalSchema: "dbo", principalTable: "Org_BrokerageTenant", principalColumn: "TenantId",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(name: "FK_Case_Intake_Iam_Account", column: x => x.SenderAccountId,
                        principalSchema: "dbo", principalTable: "Iam_Account", principalColumn: "AccountId",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(name: "FK_Case_Intake_Org_Organization", column: x => x.InsurerOrganizationId,
                        principalSchema: "dbo", principalTable: "Org_Organization", principalColumn: "OrganizationId",
                        onDelete: ReferentialAction.Restrict);
                    table.CheckConstraint("CK_Case_Intake_Route", "([InsurerOrganizationId] IS NULL AND [EvidenceId] IS NOT NULL AND [RelationshipId] IS NULL\r\n AND [ProposalVersionId] IS NULL AND [State] = 'Registered')\r\nOR ([InsurerOrganizationId] IS NOT NULL AND [EvidenceId] IS NULL\r\n AND [RelationshipId] IS NOT NULL AND [ProposalVersionId] IS NOT NULL AND [State] <> 'Registered')");
                    table.CheckConstraint("CK_Case_Intake_State", "([State] IN ('Registered','Accepted') AND [RegisteredCaseId] IS NOT NULL)\r\nOR ([State] IN ('Pending','DestinationReview','Rejected') AND [RegisteredCaseId] IS NULL)");
                    table.CheckConstraint("CK_Case_Intake_SubmittedAt_Utc", "DATEPART(tzoffset, [SubmittedAt]) = 0");
                    table.ForeignKey(
                        name: "FK_Case_Intake_Case_CaseRecord_OwnerTenantId_RegisteredCaseId",
                        columns: x => new { x.OwnerTenantId, x.RegisteredCaseId },
                        principalSchema: "dbo",
                        principalTable: "Case_CaseRecord",
                        principalColumns: new[] { "OwnerTenantId", "CaseId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Case_IntakeDecision",
                schema: "dbo",
                columns: table => new
                {
                    OwnerTenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    IntakeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Sequence = table.Column<int>(type: "int", nullable: false),
                    ActorAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Outcome = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Case_IntakeDecision", x => new { x.OwnerTenantId, x.IntakeId, x.Sequence });
                    table.ForeignKey(name: "FK_Case_IntakeDecision_Iam_Account", column: x => x.ActorAccountId,
                        principalSchema: "dbo", principalTable: "Iam_Account", principalColumn: "AccountId",
                        onDelete: ReferentialAction.Restrict);
                    table.CheckConstraint("CK_Case_IntakeDecision_Outcome", "[Outcome] IN ('Accepted','Rejected','DestinationReview') AND [Sequence] IN (1,2) AND LEN([Reason]) > 0");
                    table.CheckConstraint("CK_Case_IntakeDecision_RecordedAt_Utc", "DATEPART(tzoffset, [RecordedAt]) = 0");
                    table.ForeignKey(
                        name: "FK_Case_IntakeDecision_Case_Intake_OwnerTenantId_IntakeId",
                        columns: x => new { x.OwnerTenantId, x.IntakeId },
                        principalSchema: "dbo",
                        principalTable: "Case_Intake",
                        principalColumns: new[] { "OwnerTenantId", "IntakeId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Case_Intake_EvidenceId",
                schema: "dbo",
                table: "Case_Intake",
                column: "EvidenceId",
                unique: true,
                filter: "[EvidenceId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Case_Intake_OwnerTenantId_RegisteredCaseId",
                schema: "dbo",
                table: "Case_Intake",
                columns: new[] { "OwnerTenantId", "RegisteredCaseId" });

            migrationBuilder.CreateIndex(
                name: "IX_Case_Intake_OwnerTenantId_SenderAccountId_InsurerOrganizationId_SubmissionKey",
                schema: "dbo",
                table: "Case_Intake",
                columns: new[] { "OwnerTenantId", "SenderAccountId", "InsurerOrganizationId", "SubmissionKey" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Case_IntakeDecision",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "Case_Intake",
                schema: "dbo");
        }
    }
}
