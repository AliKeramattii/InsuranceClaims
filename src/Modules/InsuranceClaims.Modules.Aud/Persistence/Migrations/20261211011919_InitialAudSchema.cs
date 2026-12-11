using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Aud.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class InitialAudSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "dbo");

            migrationBuilder.CreateTable(
                name: "Aud_AuditEnvelope",
                schema: "dbo",
                columns: table => new
                {
                    AuditEventId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AuditKind = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    EvidenceClass = table.Column<string>(type: "varchar(1)", unicode: false, maxLength: 1, nullable: false),
                    OperationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AttemptId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ActorAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ServiceActor = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: true),
                    OwnerTenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ActingOrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ResourceKind = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: true),
                    ResourceId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ResourceVersion = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: true),
                    ActionCode = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    OutcomeCode = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: true),
                    EvidencePolicyVersion = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    CorrelationId = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    OccurredAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Aud_AuditEnvelope", x => x.AuditEventId);
                    table.CheckConstraint("CK_Aud_AuditEnvelope_Actor", "[ActorAccountId] IS NOT NULL OR [ServiceActor] IS NOT NULL");
                    table.CheckConstraint("CK_Aud_AuditEnvelope_Class", "[EvidenceClass] IN ('A','B','C')");
                    table.CheckConstraint("CK_Aud_AuditEnvelope_OccurredAt_Utc", "DATEPART(tzoffset, [OccurredAt]) = 0");
                    table.CheckConstraint("CK_Aud_AuditEnvelope_Outcome", "[EvidenceClass] <> 'C' OR [OutcomeCode] IS NOT NULL");
                });

            migrationBuilder.CreateIndex(
                name: "IX_Aud_AuditEnvelope_OperationId",
                schema: "dbo",
                table: "Aud_AuditEnvelope",
                column: "OperationId");

            migrationBuilder.CreateIndex(
                name: "IX_Aud_AuditEnvelope_OwnerTenantId_OccurredAt",
                schema: "dbo",
                table: "Aud_AuditEnvelope",
                columns: new[] { "OwnerTenantId", "OccurredAt" });

            // Audit evidence is append-only. TRUNCATE and disabling the trigger need ALTER on the
            // table, so this guards the application path, not a database administrator.
            // EXEC keeps CREATE TRIGGER first in its batch, also inside a generated script.
            migrationBuilder.Sql("""
                EXEC(N'CREATE TRIGGER [dbo].[TR_Aud_AuditEnvelope_AppendOnly]
                ON [dbo].[Aud_AuditEnvelope]
                INSTEAD OF UPDATE, DELETE
                AS
                BEGIN
                    SET NOCOUNT ON;
                    THROW 52001, ''Audit records are append-only.'', 1;
                END');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Aud_AuditEnvelope",
                schema: "dbo");
        }
    }
}
