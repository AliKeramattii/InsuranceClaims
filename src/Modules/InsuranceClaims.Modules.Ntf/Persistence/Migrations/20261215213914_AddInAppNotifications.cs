using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Ntf.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class AddInAppNotifications : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "dbo");

            migrationBuilder.CreateTable(
                name: "Ntf_InAppNotification",
                schema: "dbo",
                columns: table => new
                {
                    NotificationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OwnerTenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    MembershipId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    EventId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    EventType = table.Column<string>(type: "varchar(128)", unicode: false, maxLength: 128, nullable: false, collation: "Latin1_General_100_BIN2"),
                    SourceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ReadAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Ntf_InAppNotification", x => x.NotificationId);
                    table.CheckConstraint("CK_Ntf_InAppNotification_CreatedAt_Utc", "DATEPART(tzoffset, [CreatedAt]) = 0");
                    table.CheckConstraint("CK_Ntf_InAppNotification_ReadAt", "[ReadAt] >= [CreatedAt]");
                    table.CheckConstraint("CK_Ntf_InAppNotification_ReadAt_Utc", "DATEPART(tzoffset, [ReadAt]) = 0");
                });

            migrationBuilder.CreateIndex(
                name: "IX_Ntf_Notification_Inbox",
                schema: "dbo",
                table: "Ntf_InAppNotification",
                columns: new[] { "OwnerTenantId", "AccountId", "MembershipId", "CreatedAt", "NotificationId" },
                descending: new[] { false, false, false, true, true })
                .Annotation("SqlServer:Include", new[] { "EventType", "SourceId", "ReadAt" });

            migrationBuilder.CreateIndex(
                name: "UX_Ntf_Notification_EventRecipient",
                schema: "dbo",
                table: "Ntf_InAppNotification",
                columns: new[] { "OwnerTenantId", "EventId", "AccountId", "MembershipId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Ntf_InAppNotification",
                schema: "dbo");
        }
    }
}
