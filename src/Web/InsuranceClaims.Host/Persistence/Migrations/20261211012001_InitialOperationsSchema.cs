using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Host.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class InitialOperationsSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "dbo");

            migrationBuilder.CreateTable(
                name: "Ops_OutboxEvent",
                schema: "dbo",
                columns: table => new
                {
                    EventId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OwnerTenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    SourceKind = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    SourceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StreamVersion = table.Column<long>(type: "bigint", nullable: false),
                    EventType = table.Column<string>(type: "varchar(128)", unicode: false, maxLength: 128, nullable: false),
                    DeliveryIntentCode = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    DispatchState = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    NextEligibleAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Ops_OutboxEvent", x => x.EventId);
                    table.CheckConstraint("CK_Ops_OutboxEvent_CreatedAt_Utc", "DATEPART(tzoffset, [CreatedAt]) = 0");
                    table.CheckConstraint("CK_Ops_OutboxEvent_DispatchState", "[DispatchState] IN ('Pending','Dispatched','Unknown','Failed')");
                    table.CheckConstraint("CK_Ops_OutboxEvent_NextEligibleAt_Utc", "DATEPART(tzoffset, [NextEligibleAt]) = 0");
                });

            migrationBuilder.CreateTable(
                name: "Ops_TechnicalReceipt",
                schema: "dbo",
                columns: table => new
                {
                    ReceiptId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OperationCode = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    ContractVersion = table.Column<int>(type: "int", nullable: false),
                    ActorAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OwnerTenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ActingOrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ResourceScope = table.Column<string>(type: "varchar(128)", unicode: false, maxLength: 128, nullable: false, collation: "Latin1_General_100_BIN2"),
                    IdempotencyKey = table.Column<string>(type: "varchar(128)", unicode: false, maxLength: 128, nullable: false, collation: "Latin1_General_100_BIN2"),
                    Fingerprint = table.Column<byte[]>(type: "binary(32)", fixedLength: true, maxLength: 32, nullable: false),
                    EffectKind = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    EffectId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EffectVersion = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Ops_TechnicalReceipt", x => x.ReceiptId);
                    table.CheckConstraint("CK_Ops_TechnicalReceipt_RecordedAt_Utc", "DATEPART(tzoffset, [RecordedAt]) = 0");
                });

            migrationBuilder.CreateIndex(
                name: "IX_Ops_OutboxEvent_DispatchState_NextEligibleAt",
                schema: "dbo",
                table: "Ops_OutboxEvent",
                columns: new[] { "DispatchState", "NextEligibleAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Ops_OutboxEvent_SourceKind_SourceId_StreamVersion_EventType",
                schema: "dbo",
                table: "Ops_OutboxEvent",
                columns: new[] { "SourceKind", "SourceId", "StreamVersion", "EventType" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UX_Ops_TechnicalReceipt_ScopedKey",
                schema: "dbo",
                table: "Ops_TechnicalReceipt",
                columns: new[] { "OwnerTenantId", "ActorAccountId", "ActingOrganizationId", "OperationCode", "ContractVersion", "ResourceScope", "IdempotencyKey" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Ops_OutboxEvent",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "Ops_TechnicalReceipt",
                schema: "dbo");
        }
    }
}
