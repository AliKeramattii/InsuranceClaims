using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Iam.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class BindPersonalSessionsToTenant : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Iam_AuthenticationChallenge_PersonalPhoneKey_ChallengeGeneration",
                schema: "dbo",
                table: "Iam_AuthenticationChallenge");

            migrationBuilder.AddColumn<Guid>(
                name: "PersonalTenantId",
                schema: "dbo",
                table: "Iam_ReferenceSession",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "PersonalTenantId",
                schema: "dbo",
                table: "Iam_AuthenticationChallenge",
                type: "uniqueidentifier",
                nullable: true);

            // Historical personal records have no verified destination. Preserve them and require sign-in again.
            migrationBuilder.Sql("""
                UPDATE dbo.Iam_ReferenceSession
                SET SessionState = 'Revoked', RevocationReasonCode = 'TenantBindingRequired',
                    RevokedAt = TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00')
                WHERE ContextKind = 'Personal' AND SessionState = 'Active';

                UPDATE dbo.Iam_AuthenticationChallenge
                SET ChallengeState = 'Revoked'
                WHERE PurposeCode = 'PersonalSignIn' AND ChallengeState = 'Active';
                """);

            migrationBuilder.AddCheckConstraint(
                name: "CK_Iam_ReferenceSession_PersonalTenant",
                schema: "dbo",
                table: "Iam_ReferenceSession",
                sql: "([ContextKind] = 'Personal' AND ([PersonalTenantId] IS NOT NULL OR [SessionState] <> 'Active')) OR ([ContextKind] = 'Organization' AND [PersonalTenantId] IS NULL)");

            migrationBuilder.CreateIndex(
                name: "IX_Iam_AuthenticationChallenge_PersonalTenantId_PersonalPhoneKey_ChallengeGeneration",
                schema: "dbo",
                table: "Iam_AuthenticationChallenge",
                columns: new[] { "PersonalTenantId", "PersonalPhoneKey", "ChallengeGeneration" },
                unique: true,
                filter: "[PersonalTenantId] IS NOT NULL AND [PersonalPhoneKey] IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Iam_AuthenticationChallenge_PersonalTenant",
                schema: "dbo",
                table: "Iam_AuthenticationChallenge",
                sql: "([PurposeCode] = 'PersonalSignIn' AND [PersonalPhoneKey] IS NOT NULL AND ([PersonalTenantId] IS NOT NULL OR [ChallengeState] <> 'Active')) OR ([PurposeCode] <> 'PersonalSignIn' AND [PersonalTenantId] IS NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_Iam_ReferenceSession_PersonalTenant",
                schema: "dbo",
                table: "Iam_ReferenceSession");

            migrationBuilder.DropIndex(
                name: "IX_Iam_AuthenticationChallenge_PersonalTenantId_PersonalPhoneKey_ChallengeGeneration",
                schema: "dbo",
                table: "Iam_AuthenticationChallenge");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Iam_AuthenticationChallenge_PersonalTenant",
                schema: "dbo",
                table: "Iam_AuthenticationChallenge");

            // Dropping the binding must not turn a tenant session or code into a platform-wide one.
            // Widen the generation sequence back to one series per phone for the old unique index.
            migrationBuilder.Sql("""
                UPDATE dbo.Iam_ReferenceSession
                SET SessionState = 'Revoked', RevocationReasonCode = 'TenantBindingRemoved',
                    RevokedAt = TODATETIMEOFFSET(SYSUTCDATETIME(), '+00:00')
                WHERE ContextKind = 'Personal' AND SessionState = 'Active';

                UPDATE dbo.Iam_AuthenticationChallenge
                SET ChallengeState = 'Revoked'
                WHERE PurposeCode = 'PersonalSignIn' AND ChallengeState = 'Active';

                WITH OrderedChallenges AS (
                    SELECT ChallengeGeneration,
                        ROW_NUMBER() OVER (PARTITION BY PersonalPhoneKey ORDER BY IssuedAt, ChallengeGeneration, ChallengeId)
                            AS RestoredGeneration
                    FROM dbo.Iam_AuthenticationChallenge
                    WHERE PersonalPhoneKey IS NOT NULL
                )
                UPDATE OrderedChallenges SET ChallengeGeneration = RestoredGeneration;
                """);

            migrationBuilder.DropColumn(
                name: "PersonalTenantId",
                schema: "dbo",
                table: "Iam_ReferenceSession");

            migrationBuilder.DropColumn(
                name: "PersonalTenantId",
                schema: "dbo",
                table: "Iam_AuthenticationChallenge");

            migrationBuilder.CreateIndex(
                name: "IX_Iam_AuthenticationChallenge_PersonalPhoneKey_ChallengeGeneration",
                schema: "dbo",
                table: "Iam_AuthenticationChallenge",
                columns: new[] { "PersonalPhoneKey", "ChallengeGeneration" },
                unique: true,
                filter: "[PersonalPhoneKey] IS NOT NULL");
        }
    }
}
