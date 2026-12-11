using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace InsuranceClaims.Modules.Iam.Persistence.Migrations
{
    /// <inheritdoc />
    internal partial class InitialIamSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "dbo");

            migrationBuilder.CreateTable(
                name: "Iam_Account",
                schema: "dbo",
                columns: table => new
                {
                    AccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AccountStatus = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    SecurityGeneration = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Iam_Account", x => x.AccountId);
                    table.CheckConstraint("CK_Iam_Account_CreatedAt_Utc", "DATEPART(tzoffset, [CreatedAt]) = 0");
                    table.CheckConstraint("CK_Iam_Account_Status", "[AccountStatus] IN ('Active','Suspended','Inactive')");
                });

            migrationBuilder.CreateTable(
                name: "Iam_PhoneCredential",
                schema: "dbo",
                columns: table => new
                {
                    PhoneCredentialId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProtectedPhone = table.Column<byte[]>(type: "varbinary(512)", maxLength: 512, nullable: false),
                    NormalizedPhoneKey = table.Column<byte[]>(type: "binary(32)", fixedLength: true, maxLength: 32, nullable: false),
                    BindingState = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    VerifiedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    SupersedesPhoneCredentialId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ValidFrom = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    RevokedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Iam_PhoneCredential", x => x.PhoneCredentialId);
                    table.CheckConstraint("CK_Iam_PhoneCredential_RevokedAt_Utc", "DATEPART(tzoffset, [RevokedAt]) = 0");
                    table.CheckConstraint("CK_Iam_PhoneCredential_State", "[BindingState] IN ('Current','Conflicted','Superseded','Revoked')");
                    table.CheckConstraint("CK_Iam_PhoneCredential_ValidFrom_Utc", "DATEPART(tzoffset, [ValidFrom]) = 0");
                    table.CheckConstraint("CK_Iam_PhoneCredential_VerifiedAt_Utc", "DATEPART(tzoffset, [VerifiedAt]) = 0");
                    table.ForeignKey(
                        name: "FK_Iam_PhoneCredential_Iam_Account_AccountId",
                        column: x => x.AccountId,
                        principalSchema: "dbo",
                        principalTable: "Iam_Account",
                        principalColumn: "AccountId",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Iam_PhoneCredential_Iam_PhoneCredential_SupersedesPhoneCredentialId",
                        column: x => x.SupersedesPhoneCredentialId,
                        principalSchema: "dbo",
                        principalTable: "Iam_PhoneCredential",
                        principalColumn: "PhoneCredentialId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Iam_ReferenceSession",
                schema: "dbo",
                columns: table => new
                {
                    SessionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ReferenceVerifier = table.Column<byte[]>(type: "binary(32)", fixedLength: true, maxLength: 32, nullable: false),
                    AccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ContextKind = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    MembershipId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    ActingOrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    SessionGeneration = table.Column<int>(type: "int", nullable: false),
                    AccountGenerationAtIssue = table.Column<int>(type: "int", nullable: false),
                    AuthLevel = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    EstablishedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    AbsoluteExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    LastQualifyingActivityAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    IdleExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    SessionState = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    RevokedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    RevocationReasonCode = table.Column<string>(type: "varchar(64)", unicode: false, maxLength: 64, nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Iam_ReferenceSession", x => x.SessionId);
                    table.CheckConstraint("CK_Iam_ReferenceSession_AbsoluteExpiresAt_Utc", "DATEPART(tzoffset, [AbsoluteExpiresAt]) = 0");
                    table.CheckConstraint("CK_Iam_ReferenceSession_Context", "([ContextKind] = 'Personal' AND [MembershipId] IS NULL AND [ActingOrganizationId] IS NULL) OR ([ContextKind] = 'Organization' AND [MembershipId] IS NOT NULL AND [ActingOrganizationId] IS NOT NULL)");
                    table.CheckConstraint("CK_Iam_ReferenceSession_EstablishedAt_Utc", "DATEPART(tzoffset, [EstablishedAt]) = 0");
                    table.CheckConstraint("CK_Iam_ReferenceSession_IdleExpiresAt_Utc", "DATEPART(tzoffset, [IdleExpiresAt]) = 0");
                    table.CheckConstraint("CK_Iam_ReferenceSession_LastQualifyingActivityAt_Utc", "DATEPART(tzoffset, [LastQualifyingActivityAt]) = 0");
                    table.CheckConstraint("CK_Iam_ReferenceSession_Lifetime", "[AbsoluteExpiresAt] > [EstablishedAt] AND [AbsoluteExpiresAt] <= DATEADD(hour, CASE [ContextKind] WHEN 'Personal' THEN 2 ELSE 8 END, [EstablishedAt]) AND [IdleExpiresAt] <= [AbsoluteExpiresAt]");
                    table.CheckConstraint("CK_Iam_ReferenceSession_RevokedAt_Utc", "DATEPART(tzoffset, [RevokedAt]) = 0");
                    table.CheckConstraint("CK_Iam_ReferenceSession_State", "[SessionState] IN ('Active','Rotated','Expired','Revoked')");
                    table.ForeignKey(
                        name: "FK_Iam_ReferenceSession_Iam_Account_AccountId",
                        column: x => x.AccountId,
                        principalSchema: "dbo",
                        principalTable: "Iam_Account",
                        principalColumn: "AccountId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Iam_StaffCredential",
                schema: "dbo",
                columns: table => new
                {
                    StaffCredentialId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LoginIdentifierKey = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    CredentialState = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    PasswordVerifier = table.Column<string>(type: "varchar(512)", unicode: false, maxLength: 512, nullable: true),
                    FactorVersion = table.Column<int>(type: "int", nullable: false),
                    ChangedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    RevokedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Iam_StaffCredential", x => x.StaffCredentialId);
                    table.CheckConstraint("CK_Iam_StaffCredential_ActiveHasPassword", "[CredentialState] <> 'Active' OR [PasswordVerifier] IS NOT NULL");
                    table.CheckConstraint("CK_Iam_StaffCredential_ChangedAt_Utc", "DATEPART(tzoffset, [ChangedAt]) = 0");
                    table.CheckConstraint("CK_Iam_StaffCredential_Revoked", "[CredentialState] <> 'Revoked' OR [RevokedAt] IS NOT NULL");
                    table.CheckConstraint("CK_Iam_StaffCredential_RevokedAt_Utc", "DATEPART(tzoffset, [RevokedAt]) = 0");
                    table.CheckConstraint("CK_Iam_StaffCredential_State", "[CredentialState] IN ('Active','Suspended','Revoked')");
                    table.ForeignKey(
                        name: "FK_Iam_StaffCredential_Iam_Account_AccountId",
                        column: x => x.AccountId,
                        principalSchema: "dbo",
                        principalTable: "Iam_Account",
                        principalColumn: "AccountId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Iam_AuthenticationChallenge",
                schema: "dbo",
                columns: table => new
                {
                    ChallengeId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AccountId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    PhoneCredentialId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    PurposeCode = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    ContextBinding = table.Column<byte[]>(type: "binary(32)", fixedLength: true, maxLength: 32, nullable: false),
                    FactorEvidenceRef = table.Column<string>(type: "varchar(256)", unicode: false, maxLength: 256, nullable: true),
                    CaptchaResultRef = table.Column<string>(type: "varchar(256)", unicode: false, maxLength: 256, nullable: true),
                    ChallengeGeneration = table.Column<int>(type: "int", nullable: false),
                    OtpVerifier = table.Column<byte[]>(type: "binary(32)", fixedLength: true, maxLength: 32, nullable: true),
                    IssuedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ResendEligibleAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    FailedAttemptCount = table.Column<int>(type: "int", nullable: false),
                    CooldownUntil = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ChallengeState = table.Column<string>(type: "varchar(32)", unicode: false, maxLength: 32, nullable: false),
                    ConsumedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Iam_AuthenticationChallenge", x => x.ChallengeId);
                    table.CheckConstraint("CK_Iam_AuthenticationChallenge_Attempts", "[FailedAttemptCount] >= 0");
                    table.CheckConstraint("CK_Iam_AuthenticationChallenge_Consumed", "([ChallengeState] = 'Consumed' AND [ConsumedAt] IS NOT NULL) OR ([ChallengeState] <> 'Consumed' AND [ConsumedAt] IS NULL)");
                    table.CheckConstraint("CK_Iam_AuthenticationChallenge_ConsumedAt_Utc", "DATEPART(tzoffset, [ConsumedAt]) = 0");
                    table.CheckConstraint("CK_Iam_AuthenticationChallenge_CooldownUntil_Utc", "DATEPART(tzoffset, [CooldownUntil]) = 0");
                    table.CheckConstraint("CK_Iam_AuthenticationChallenge_ExpiresAt_Utc", "DATEPART(tzoffset, [ExpiresAt]) = 0");
                    table.CheckConstraint("CK_Iam_AuthenticationChallenge_IssuedAt_Utc", "DATEPART(tzoffset, [IssuedAt]) = 0");
                    table.CheckConstraint("CK_Iam_AuthenticationChallenge_Lifetime", "[ExpiresAt] > [IssuedAt] AND [ExpiresAt] <= DATEADD(minute, 5, [IssuedAt])");
                    table.CheckConstraint("CK_Iam_AuthenticationChallenge_ResendEligibleAt_Utc", "DATEPART(tzoffset, [ResendEligibleAt]) = 0");
                    table.CheckConstraint("CK_Iam_AuthenticationChallenge_State", "[ChallengeState] IN ('Active','Consumed','Revoked','Expired')");
                    table.ForeignKey(
                        name: "FK_Iam_AuthenticationChallenge_Iam_Account_AccountId",
                        column: x => x.AccountId,
                        principalSchema: "dbo",
                        principalTable: "Iam_Account",
                        principalColumn: "AccountId",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Iam_AuthenticationChallenge_Iam_PhoneCredential_PhoneCredentialId",
                        column: x => x.PhoneCredentialId,
                        principalSchema: "dbo",
                        principalTable: "Iam_PhoneCredential",
                        principalColumn: "PhoneCredentialId",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Iam_AuthenticationChallenge_AccountId",
                schema: "dbo",
                table: "Iam_AuthenticationChallenge",
                column: "AccountId");

            migrationBuilder.CreateIndex(
                name: "IX_Iam_AuthenticationChallenge_ContextBinding_PurposeCode_ChallengeState",
                schema: "dbo",
                table: "Iam_AuthenticationChallenge",
                columns: new[] { "ContextBinding", "PurposeCode", "ChallengeState" });

            migrationBuilder.CreateIndex(
                name: "IX_Iam_AuthenticationChallenge_PhoneCredentialId",
                schema: "dbo",
                table: "Iam_AuthenticationChallenge",
                column: "PhoneCredentialId");

            migrationBuilder.CreateIndex(
                name: "IX_Iam_PhoneCredential_AccountId",
                schema: "dbo",
                table: "Iam_PhoneCredential",
                column: "AccountId");

            migrationBuilder.CreateIndex(
                name: "IX_Iam_PhoneCredential_NormalizedPhoneKey",
                schema: "dbo",
                table: "Iam_PhoneCredential",
                column: "NormalizedPhoneKey");

            migrationBuilder.CreateIndex(
                name: "IX_Iam_PhoneCredential_SupersedesPhoneCredentialId",
                schema: "dbo",
                table: "Iam_PhoneCredential",
                column: "SupersedesPhoneCredentialId");

            migrationBuilder.CreateIndex(
                name: "IX_Iam_ReferenceSession_AccountId_SessionState",
                schema: "dbo",
                table: "Iam_ReferenceSession",
                columns: new[] { "AccountId", "SessionState" });

            migrationBuilder.CreateIndex(
                name: "IX_Iam_ReferenceSession_ReferenceVerifier",
                schema: "dbo",
                table: "Iam_ReferenceSession",
                column: "ReferenceVerifier",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Iam_StaffCredential_AccountId",
                schema: "dbo",
                table: "Iam_StaffCredential",
                column: "AccountId");

            migrationBuilder.CreateIndex(
                name: "IX_Iam_StaffCredential_LoginIdentifierKey",
                schema: "dbo",
                table: "Iam_StaffCredential",
                column: "LoginIdentifierKey",
                unique: true,
                filter: "[RevokedAt] IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Iam_AuthenticationChallenge",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "Iam_ReferenceSession",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "Iam_StaffCredential",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "Iam_PhoneCredential",
                schema: "dbo");

            migrationBuilder.DropTable(
                name: "Iam_Account",
                schema: "dbo");
        }
    }
}
