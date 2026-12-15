using System.Data.Common;
using InsuranceClaims.Shared.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace InsuranceClaims.Modules.Iam.Persistence;

internal sealed class IamDbContext(DbContextOptions<IamDbContext> options) : DbContext(options)
{
    internal const string TablePrefix = "Iam_";

    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<PhoneCredential> PhoneCredentials => Set<PhoneCredential>();
    public DbSet<StaffCredential> StaffCredentials => Set<StaffCredential>();
    public DbSet<AuthenticationChallenge> AuthenticationChallenges => Set<AuthenticationChallenge>();
    public DbSet<ReferenceSession> ReferenceSessions => Set<ReferenceSession>();

    internal static IamDbContext Create(string connectionString) =>
        new(ModulePersistence.Options<IamDbContext>(connectionString, TablePrefix));

    internal static IamDbContext Create(DbConnection connection) =>
        new(ModulePersistence.Options<IamDbContext>(connection, TablePrefix));

    public DbSet<PlatformRoleGrant> PlatformRoleGrants => Set<PlatformRoleGrant>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Account>(account =>
        {
            account.HasKey(x => x.AccountId);
            account.Property(x => x.AccountStatus).IsCode();
            account.ToTable(t => t.HasCheckConstraint(
                "CK_Iam_Account_Status", "[AccountStatus] IN ('Active','Suspended','Inactive')"));
        });

        modelBuilder.Entity<PhoneCredential>(phone =>
        {
            phone.HasKey(x => x.PhoneCredentialId);
            phone.Property(x => x.ProtectedPhone).HasMaxLength(512);
            phone.Property(x => x.NormalizedPhoneKey).IsDigest();
            phone.Property(x => x.BindingState).IsCode();
            phone.HasOne<Account>().WithMany().HasForeignKey(x => x.AccountId);
            phone.HasOne<PhoneCredential>().WithMany().HasForeignKey(x => x.SupersedesPhoneCredentialId);
            // Not unique: the rule for a number claimed by two accounts is still open (Q-027).
            phone.HasIndex(x => x.NormalizedPhoneKey);
            phone.ToTable(t => t.HasCheckConstraint(
                "CK_Iam_PhoneCredential_State",
                "[BindingState] IN ('Current','Conflicted','Superseded','Revoked')"));
        });

        modelBuilder.Entity<StaffCredential>(staff =>
        {
            staff.HasKey(x => x.StaffCredentialId);
            staff.Property(x => x.LoginIdentifierKey).HasMaxLength(256);
            staff.Property(x => x.CredentialState).IsCode();
            staff.Property(x => x.PasswordVerifier).HasMaxLength(512).IsUnicode(false);
            staff.Property(x => x.RowVersion).IsRowVersion();
            staff.HasOne<Account>().WithMany().HasForeignKey(x => x.AccountId);
            // One live credential per login identifier, so a login can never resolve to two accounts (K-05).
            staff.HasIndex(x => x.LoginIdentifierKey).IsUnique().HasFilter("[RevokedAt] IS NULL");
            staff.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Iam_StaffCredential_State",
                    "[CredentialState] IN ('Active','Suspended','Revoked')");
                t.HasCheckConstraint("CK_Iam_StaffCredential_ActiveHasPassword",
                    "[CredentialState] <> 'Active' OR [PasswordVerifier] IS NOT NULL");
                t.HasCheckConstraint("CK_Iam_StaffCredential_Revoked",
                    "[CredentialState] <> 'Revoked' OR [RevokedAt] IS NOT NULL");
                // The fifth wrong password in a row must lock, so an unlocked credential never holds five.
                t.HasCheckConstraint("CK_Iam_StaffCredential_Lockout",
                    "[FailedSignInCount] >= 0 AND ([FailedSignInCount] < 5 OR [LockedUntil] IS NOT NULL)");
            });
        });

        modelBuilder.Entity<AuthenticationChallenge>(challenge =>
        {
            challenge.HasKey(x => x.ChallengeId);
            challenge.Property(x => x.PurposeCode).IsCode();
            challenge.Property(x => x.ContextBinding).IsDigest();
            challenge.Property(x => x.PersonalPhoneKey).IsDigest();
            challenge.Property(x => x.FactorEvidenceRef).HasMaxLength(256).IsUnicode(false);
            challenge.Property(x => x.CaptchaResultRef).HasMaxLength(256).IsUnicode(false);
            challenge.Property(x => x.OtpVerifier).IsDigest();
            challenge.Property(x => x.ChallengeState).IsCode();
            challenge.Property(x => x.RowVersion).IsRowVersion();
            challenge.HasOne<Account>().WithMany().HasForeignKey(x => x.AccountId);
            challenge.HasOne<PhoneCredential>().WithMany().HasForeignKey(x => x.PhoneCredentialId);
            challenge.HasIndex(x => new { x.ContextBinding, x.PurposeCode, x.ChallengeState });
            // The filtered index below would otherwise replace the one that serves the foreign key.
            challenge.HasIndex(x => x.AccountId);
            // Only the newest code of an account can be live for a purpose.
            challenge.HasIndex(x => new { x.AccountId, x.PurposeCode }, "UX_Iam_AuthenticationChallenge_OneActive")
                .IsUnique()
                .HasFilter("[ChallengeState] = 'Active' AND [AccountId] IS NOT NULL");
            challenge.HasIndex(x => new { x.PersonalTenantId, x.PersonalPhoneKey, x.ChallengeGeneration })
                .IsUnique()
                .HasFilter("[PersonalTenantId] IS NOT NULL AND [PersonalPhoneKey] IS NOT NULL");
            challenge.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Iam_AuthenticationChallenge_State",
                    "[ChallengeState] IN ('Active','Consumed','Revoked','Expired')");
                // An OTP lives at most five minutes.
                t.HasCheckConstraint("CK_Iam_AuthenticationChallenge_Lifetime",
                    "[ExpiresAt] > [IssuedAt] AND [ExpiresAt] <= DATEADD(minute, 5, [IssuedAt])");
                t.HasCheckConstraint("CK_Iam_AuthenticationChallenge_Attempts", "[FailedAttemptCount] >= 0");
                t.HasCheckConstraint("CK_Iam_AuthenticationChallenge_PersonalTenant",
                    "([PurposeCode] = 'PersonalSignIn' AND [PersonalPhoneKey] IS NOT NULL "
                    + "AND ([PersonalTenantId] IS NOT NULL OR [ChallengeState] <> 'Active')) "
                    + "OR ([PurposeCode] <> 'PersonalSignIn' AND [PersonalTenantId] IS NULL)");
                t.HasCheckConstraint("CK_Iam_AuthenticationChallenge_StaffTenant",
                    "[StaffTenantId] IS NULL OR [PurposeCode] = 'StaffSignIn'");
                t.HasCheckConstraint("CK_Iam_AuthenticationChallenge_Consumed",
                    "([ChallengeState] = 'Consumed' AND [ConsumedAt] IS NOT NULL) OR ([ChallengeState] <> 'Consumed' AND [ConsumedAt] IS NULL)");
            });
        });

        modelBuilder.Entity<PlatformRoleGrant>(grant =>
        {
            grant.HasKey(x => x.PlatformGrantId);
            grant.HasAlternateKey(x => new { x.PlatformGrantId, x.AccountId });
            grant.HasOne<Account>().WithMany().HasForeignKey(x => x.AccountId);
            grant.Property(x => x.RoleCode).IsCode(64);
            grant.Property(x => x.GrantState).IsCode();
            grant.HasIndex(x => x.AuthorityDecisionId).IsUnique();
            grant.HasIndex(x => x.AccountId).IsUnique().HasFilter("[GrantState] = 'Active'");
            grant.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Iam_PlatformRoleGrant_State",
                    "[RoleCode] = 'PlatformSuperAdmin' AND [GrantState] IN ('Active','Suspended','Revoked')");
                t.HasCheckConstraint("CK_Iam_PlatformRoleGrant_Evidence",
                    "[AuthorityDecisionId] <> '00000000-0000-0000-0000-000000000000' AND "
                    + "[OwnerApprovalEvidenceId] <> '00000000-0000-0000-0000-000000000000' AND "
                    + "[IdentityEvidenceId] <> '00000000-0000-0000-0000-000000000000'");
                t.HasCheckConstraint("CK_Iam_PlatformRoleGrant_Effective",
                    "[EffectiveUntil] IS NULL OR [EffectiveUntil] > [EffectiveFrom]");
            });
        });

        modelBuilder.Entity<ReferenceSession>(session =>
        {
            session.HasKey(x => x.SessionId);
            session.Property(x => x.ReferenceVerifier).IsDigest();
            session.Property(x => x.ContextKind).IsCode();
            session.Property(x => x.AuthLevel).IsCode();
            session.Property(x => x.SessionState).IsCode();
            session.Property(x => x.RevocationReasonCode).IsCode(64);
            session.Property(x => x.RowVersion).IsRowVersion();
            session.HasOne<Account>().WithMany().HasForeignKey(x => x.AccountId);
            session.HasOne<PlatformRoleGrant>().WithMany()
                .HasForeignKey(x => new { x.PlatformGrantId, x.AccountId })
                .HasPrincipalKey(x => new { x.PlatformGrantId, x.AccountId })
                .OnDelete(DeleteBehavior.Restrict);
            session.HasIndex(x => x.ReferenceVerifier).IsUnique();
            session.HasIndex(x => new { x.AccountId, x.SessionState });
            session.HasIndex(x => new { x.ActingOrganizationId, x.SessionState });
            session.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Iam_ReferenceSession_State",
                    "[SessionState] IN ('Active','Rotated','Expired','Revoked')");
                t.HasCheckConstraint("CK_Iam_ReferenceSession_Context",
                    "([ContextKind] = 'Personal' AND [MembershipId] IS NULL AND [ActingOrganizationId] IS NULL AND [PlatformGrantId] IS NULL) "
                    + "OR ([ContextKind] = 'Organization' AND [MembershipId] IS NOT NULL AND [ActingOrganizationId] IS NOT NULL AND [PlatformGrantId] IS NULL) "
                    + "OR ([ContextKind] = 'Platform' AND [MembershipId] IS NULL AND [ActingOrganizationId] IS NULL AND [PlatformGrantId] IS NOT NULL AND [AuthLevel] = 'Mfa')");
                t.HasCheckConstraint("CK_Iam_ReferenceSession_PersonalTenant",
                    "([ContextKind] = 'Personal' AND ([PersonalTenantId] IS NOT NULL OR [SessionState] <> 'Active')) "
                    + "OR ([ContextKind] IN ('Organization','Platform') AND [PersonalTenantId] IS NULL)");
                t.HasCheckConstraint("CK_Iam_ReferenceSession_StaffTenant",
                    "[StaffTenantId] IS NULL OR [ContextKind] = 'Organization'");
                // Absolute ceiling: personal 2 hours, platform 4 hours, organization 8 hours (ADR-082).
                t.HasCheckConstraint("CK_Iam_ReferenceSession_Lifetime",
                    "[AbsoluteExpiresAt] > [EstablishedAt] AND [AbsoluteExpiresAt] <= DATEADD(hour, CASE [ContextKind] WHEN 'Personal' THEN 2 WHEN 'Platform' THEN 4 ELSE 8 END, [EstablishedAt]) AND [IdleExpiresAt] <= [AbsoluteExpiresAt]");
            });
        });

        modelBuilder.ApplyModuleConventions(TablePrefix);
    }
}

internal sealed class IamDbContextFactory : IDesignTimeDbContextFactory<IamDbContext>
{
    public IamDbContext CreateDbContext(string[] args) =>
        IamDbContext.Create(ModulePersistence.DesignTimeConnectionString);
}
