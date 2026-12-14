using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Iam.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class BindStaffSessionsToTenant : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "StaffTenantId",
                schema: "dbo",
                table: "Iam_ReferenceSession",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "StaffTenantId",
                schema: "dbo",
                table: "Iam_AuthenticationChallenge",
                type: "uniqueidentifier",
                nullable: true);

            // Legacy staff records do not distinguish a brokerage domain from the shared host.
            migrationBuilder.Sql("""
                UPDATE dbo.Iam_ReferenceSession
                SET SessionState = 'Revoked', RevocationReasonCode = 'TenantBindingRequired',
                    RevokedAt = TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00')
                WHERE ContextKind = 'Organization' AND SessionState = 'Active';

                UPDATE dbo.Iam_AuthenticationChallenge
                SET ChallengeState = 'Revoked'
                WHERE PurposeCode = 'StaffSignIn' AND ChallengeState = 'Active';
                """);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Iam_ReferenceSession_StaffTenant",
                schema: "dbo",
                table: "Iam_ReferenceSession",
                sql: "[StaffTenantId] IS NULL OR [ContextKind] = 'Organization'");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Iam_AuthenticationChallenge_StaffTenant",
                schema: "dbo",
                table: "Iam_AuthenticationChallenge",
                sql: "[StaffTenantId] IS NULL OR [PurposeCode] = 'StaffSignIn'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Removing the binding must not make a brokerage session or code valid on another host.
            migrationBuilder.Sql("""
                UPDATE dbo.Iam_ReferenceSession
                SET SessionState = 'Revoked', RevocationReasonCode = 'TenantBindingRemoved',
                    RevokedAt = TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00')
                WHERE StaffTenantId IS NOT NULL AND SessionState = 'Active';

                UPDATE dbo.Iam_AuthenticationChallenge
                SET ChallengeState = 'Revoked'
                WHERE StaffTenantId IS NOT NULL AND ChallengeState = 'Active';
                """);

            migrationBuilder.DropCheckConstraint(
                name: "CK_Iam_ReferenceSession_StaffTenant",
                schema: "dbo",
                table: "Iam_ReferenceSession");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Iam_AuthenticationChallenge_StaffTenant",
                schema: "dbo",
                table: "Iam_AuthenticationChallenge");

            migrationBuilder.DropColumn(
                name: "StaffTenantId",
                schema: "dbo",
                table: "Iam_ReferenceSession");

            migrationBuilder.DropColumn(
                name: "StaffTenantId",
                schema: "dbo",
                table: "Iam_AuthenticationChallenge");
        }
    }
}
