using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Ntf.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class TrackBusinessSms : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "SmsState",
                schema: "dbo",
                table: "Ntf_InAppNotification",
                type: "varchar(16)",
                unicode: false,
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "SmsUpdatedAt",
                schema: "dbo",
                table: "Ntf_InAppNotification",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Ntf_InAppNotification_SmsState_CreatedAt",
                schema: "dbo",
                table: "Ntf_InAppNotification",
                columns: new[] { "SmsState", "CreatedAt" },
                filter: "[SmsState] IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Ntf_InAppNotification_Sms",
                schema: "dbo",
                table: "Ntf_InAppNotification",
                sql: "[SmsState] IN ('Pending','Unknown','Accepted','Delivered','Failed','Suppressed')");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Ntf_InAppNotification_SmsUpdatedAt_Utc",
                schema: "dbo",
                table: "Ntf_InAppNotification",
                sql: "DATEPART(tzoffset, [SmsUpdatedAt]) = 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Ntf_InAppNotification_SmsState_CreatedAt",
                schema: "dbo",
                table: "Ntf_InAppNotification");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Ntf_InAppNotification_Sms",
                schema: "dbo",
                table: "Ntf_InAppNotification");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Ntf_InAppNotification_SmsUpdatedAt_Utc",
                schema: "dbo",
                table: "Ntf_InAppNotification");

            migrationBuilder.DropColumn(
                name: "SmsState",
                schema: "dbo",
                table: "Ntf_InAppNotification");

            migrationBuilder.DropColumn(
                name: "SmsUpdatedAt",
                schema: "dbo",
                table: "Ntf_InAppNotification");
        }
    }
}
