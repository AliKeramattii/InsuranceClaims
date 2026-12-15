using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Org.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class AddBrokerageSubscriptionRecords : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Org_SubscriptionRecord",
                schema: "dbo",
                columns: table => new
                {
                    SubscriptionRecordId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrganizationType = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    VersionNumber = table.Column<int>(type: "int", nullable: false),
                    PeriodStart = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    PeriodEnd = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    SubscriptionStatus = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    DecisionReference = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RecordedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ActorAccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Org_SubscriptionRecord", x => x.SubscriptionRecordId);
                    table.CheckConstraint("CK_Org_SubscriptionRecord_Brokerage", "[OrganizationType] = 'Brokerage'");
                    table.CheckConstraint("CK_Org_SubscriptionRecord_Period", "[PeriodStart] < [PeriodEnd]");
                    table.CheckConstraint("CK_Org_SubscriptionRecord_PeriodEnd_Utc", "DATEPART(tzoffset, [PeriodEnd]) = 0");
                    table.CheckConstraint("CK_Org_SubscriptionRecord_PeriodStart_Utc", "DATEPART(tzoffset, [PeriodStart]) = 0");
                    table.CheckConstraint("CK_Org_SubscriptionRecord_RecordedAt_Utc", "DATEPART(tzoffset, [RecordedAt]) = 0");
                    table.CheckConstraint("CK_Org_SubscriptionRecord_Version", "[VersionNumber] > 0");
                    table.ForeignKey(
                        name: "FK_Org_SubscriptionRecord_Org_Organization_OrganizationId_OrganizationType",
                        columns: x => new { x.OrganizationId, x.OrganizationType },
                        principalSchema: "dbo",
                        principalTable: "Org_Organization",
                        principalColumns: new[] { "OrganizationId", "OrganizationType" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Org_SubscriptionRecord_OrganizationId_OrganizationType",
                schema: "dbo",
                table: "Org_SubscriptionRecord",
                columns: new[] { "OrganizationId", "OrganizationType" });

            migrationBuilder.CreateIndex(
                name: "IX_Org_SubscriptionRecord_OrganizationId_VersionNumber",
                schema: "dbo",
                table: "Org_SubscriptionRecord",
                columns: new[] { "OrganizationId", "VersionNumber" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Org_SubscriptionRecord",
                schema: "dbo");
        }
    }
}
