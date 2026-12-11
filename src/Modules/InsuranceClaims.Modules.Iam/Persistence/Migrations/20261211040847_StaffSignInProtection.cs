using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Iam.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class StaffSignInProtection : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "FailedSignInCount",
                schema: "dbo",
                table: "Iam_StaffCredential",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "LockedUntil",
                schema: "dbo",
                table: "Iam_StaffCredential",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Iam_StaffCredential_LockedUntil_Utc",
                schema: "dbo",
                table: "Iam_StaffCredential",
                sql: "DATEPART(tzoffset, [LockedUntil]) = 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Iam_StaffCredential_Lockout",
                schema: "dbo",
                table: "Iam_StaffCredential",
                sql: "[FailedSignInCount] >= 0 AND ([FailedSignInCount] < 5 OR [LockedUntil] IS NOT NULL)");

            migrationBuilder.CreateIndex(
                name: "UX_Iam_AuthenticationChallenge_OneActive",
                schema: "dbo",
                table: "Iam_AuthenticationChallenge",
                columns: new[] { "AccountId", "PurposeCode" },
                unique: true,
                filter: "[ChallengeState] = 'Active' AND [AccountId] IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Iam_StaffCredential_LockedUntil_Utc",
                schema: "dbo",
                table: "Iam_StaffCredential");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Iam_StaffCredential_Lockout",
                schema: "dbo",
                table: "Iam_StaffCredential");

            migrationBuilder.DropIndex(
                name: "UX_Iam_AuthenticationChallenge_OneActive",
                schema: "dbo",
                table: "Iam_AuthenticationChallenge");

            migrationBuilder.DropColumn(
                name: "FailedSignInCount",
                schema: "dbo",
                table: "Iam_StaffCredential");

            migrationBuilder.DropColumn(
                name: "LockedUntil",
                schema: "dbo",
                table: "Iam_StaffCredential");
        }
    }
}
