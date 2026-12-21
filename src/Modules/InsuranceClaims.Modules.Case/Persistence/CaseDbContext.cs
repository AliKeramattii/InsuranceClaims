using System.Data.Common;
using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Shared.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace InsuranceClaims.Modules.Case.Persistence;

internal sealed class CaseDbContext(DbContextOptions<CaseDbContext> options, ICurrentTenant? currentTenant)
    : DbContext(options)
{
    internal const string TablePrefix = "Case_";

    private const string States = "('Draft','Open','DestinationReview','Duplicate','Cancelled','Closed')";

    public DbSet<Representation> Representations => Set<Representation>();
    public DbSet<Intake> Intakes => Set<Intake>();
    public DbSet<IntakeDecision> IntakeDecisions => Set<IntakeDecision>();
    public DbSet<CaseRecord> CaseRecords => Set<CaseRecord>();
    public DbSet<CaseHistory> CaseHistory => Set<CaseHistory>();
    public DbSet<CaseVehicle> CaseVehicles => Set<CaseVehicle>();

    public DbSet<CaseParty> CaseParties => Set<CaseParty>();
    public DbSet<CasePartyRole> CasePartyRoles => Set<CasePartyRole>();
    public DbSet<PersonalCaseGrant> PersonalCaseGrants => Set<PersonalCaseGrant>();
    public DbSet<CaseInsurancePolicy> CaseInsurancePolicies => Set<CaseInsurancePolicy>();

    public DbSet<CaseReview> CaseReviews => Set<CaseReview>();

    public DbSet<CaseDuplicate> CaseDuplicates => Set<CaseDuplicate>();

    /// <summary>Null until a tenant is established; queries then return nothing and saves are refused.</summary>
    private Guid? IntakeTenantId { get; init; }
    private Guid? CurrentTenantId => currentTenant?.Context?.TenantId ?? IntakeTenantId;

    internal static CaseDbContext ForIntake(DbContextOptions<CaseDbContext> options, Guid authorizedTenant) =>
        new(options, null) { IntakeTenantId = authorizedTenant };

    /// <summary>A context without a tenant, for migrations and checks that need none.</summary>
    internal static CaseDbContext Create(string connectionString, ICurrentTenant? tenant = null) =>
        new(ModulePersistence.Options<CaseDbContext>(connectionString, TablePrefix), tenant);

    internal static CaseDbContext Create(DbConnection connection, ICurrentTenant? tenant = null) =>
        new(ModulePersistence.Options<CaseDbContext>(connection, TablePrefix), tenant);

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        TenantIsolation.EnsureWritesStayInTenant(ChangeTracker, CurrentTenantId);
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        TenantIsolation.EnsureWritesStayInTenant(ChangeTracker, CurrentTenantId);
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Representation>(row =>
        {
            row.HasKey(x => new { x.OwnerTenantId, x.RequestId });
            row.HasQueryFilter(TenantIsolation.FilterName, x => x.OwnerTenantId == CurrentTenantId);
            row.Property(x => x.RowVersion).IsRowVersion();
            row.HasIndex(x => new { x.OwnerTenantId, x.ApplicantId, x.EvidenceId, x.EvidenceVersionId }).IsUnique();
            row.HasIndex(x => new { x.OwnerTenantId, x.DecisionId }).IsUnique().HasFilter("[DecisionId] IS NOT NULL");
            row.HasOne<CaseRecord>().WithMany().HasForeignKey(x => new { x.OwnerTenantId, x.CaseId })
                .OnDelete(DeleteBehavior.Restrict);
            row.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Case_Representation_Review", """
                    ([ReviewerId] IS NULL AND [ReviewedAt] IS NULL AND [DecisionId] IS NULL AND [CaseId] IS NULL
                     AND [PartyId] IS NULL AND [EffectiveFrom] IS NULL)
                    OR ([ReviewerId] IS NOT NULL AND [ReviewerId] <> [ApplicantId] AND [ReviewedAt] IS NOT NULL
                     AND [ReviewedAt] >= [RequestedAt] AND [DecisionId] IS NOT NULL AND [CaseId] IS NOT NULL AND [PartyId] IS NOT NULL)
                    """);
                t.HasCheckConstraint("CK_Case_Representation_Window", """
                    ([EffectiveFrom] IS NULL AND [ExpiresAt] IS NULL)
                    OR ([EffectiveFrom] IS NOT NULL AND [ExpiresAt] IS NOT NULL AND [EffectiveFrom] < [ExpiresAt])
                    """);
                t.HasCheckConstraint("CK_Case_Representation_Revocation", """
                    ([RevokedAt] IS NULL AND [RevokedBy] IS NULL AND [RevocationId] IS NULL)
                    OR ([RevokedAt] IS NOT NULL AND [RevokedBy] IS NOT NULL AND [RevocationId] IS NOT NULL
                     AND [EffectiveFrom] IS NOT NULL AND [RevokedAt] >= [ReviewedAt])
                    """);
            });
        });
        modelBuilder.Entity<Intake>(row =>
        {
            row.HasKey(x => new { x.OwnerTenantId, x.IntakeId });
            row.HasQueryFilter(TenantIsolation.FilterName, x => x.OwnerTenantId == CurrentTenantId);
            row.Property(x => x.State).IsCode(32);
            row.Property(x => x.SubmissionKey).IsCode(128).UseCollation("Latin1_General_100_BIN2");
            row.Property(x => x.RowVersion).IsRowVersion();
            row.HasIndex(x => new { x.OwnerTenantId, x.SenderAccountId, x.InsurerOrganizationId, x.SubmissionKey })
                .IsUnique().HasFilter(null);
            row.HasIndex(x => x.EvidenceId).IsUnique().HasFilter("[EvidenceId] IS NOT NULL");
            row.HasOne<CaseRecord>().WithMany().HasForeignKey(x => new { x.OwnerTenantId, x.RegisteredCaseId });
            row.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Case_Intake_Route", """
                    ([InsurerOrganizationId] IS NULL AND [EvidenceId] IS NOT NULL AND [RelationshipId] IS NULL
                     AND [ProposalVersionId] IS NULL AND [State] = 'Registered')
                    OR ([InsurerOrganizationId] IS NOT NULL AND [EvidenceId] IS NULL
                     AND [RelationshipId] IS NOT NULL AND [ProposalVersionId] IS NOT NULL AND [State] <> 'Registered')
                    """);
                t.HasCheckConstraint("CK_Case_Intake_State", """
                    ([State] IN ('Registered','Accepted') AND [RegisteredCaseId] IS NOT NULL)
                    OR ([State] IN ('Pending','DestinationReview','Rejected') AND [RegisteredCaseId] IS NULL)
                    """);
            });
        });
        modelBuilder.Entity<IntakeDecision>(row =>
        {
            row.HasKey(x => new { x.OwnerTenantId, x.IntakeId, x.Sequence });
            row.HasOne<Intake>().WithMany().HasForeignKey(x => new { x.OwnerTenantId, x.IntakeId });
            row.HasQueryFilter(TenantIsolation.FilterName, x => x.OwnerTenantId == CurrentTenantId);
            row.Property(x => x.Outcome).IsCode(32);
            row.Property(x => x.Reason).HasMaxLength(500);
            row.ToTable(t => t.HasCheckConstraint("CK_Case_IntakeDecision_Outcome",
                "[Outcome] IN ('Accepted','Rejected','DestinationReview') AND [Sequence] IN (1,2) AND LEN([Reason]) > 0"));
        });

        modelBuilder.Entity<CaseRecord>(record =>
        {
            record.HasKey(x => new { x.OwnerTenantId, x.CaseId });
            record.Property(x => x.CaseId).ValueGeneratedNever();
            record.Property(x => x.RegistrationRoute).IsCode();
            record.Property(x => x.State).IsCode();
            record.Property(x => x.AccidentKind).IsCode(64);
            record.Property(x => x.LossKind).IsCode();
            record.Property(x => x.ManualAddress).HasMaxLength(1000);
            record.Property(x => x.Latitude).HasPrecision(9, 6);
            record.Property(x => x.Longitude).HasPrecision(9, 6);
            record.ToTable(t => t.HasCheckConstraint("CK_Case_CaseRecord_Point",
                "([Latitude] IS NULL AND [Longitude] IS NULL) OR ([Latitude] IS NOT NULL AND [Longitude] IS NOT NULL AND [Latitude] BETWEEN -90 AND 90 AND [Longitude] BETWEEN -180 AND 180)"));
            record.Property(x => x.RegistrantMobile).HasMaxLength(11).IsUnicode(false);
            record.Property(x => x.RowVersion).IsRowVersion();
            record.HasIndex(x => new { x.OwnerTenantId, x.State, x.CreatedAt });
            record.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Case_CaseRecord_State", $"[State] IN {States}");
                t.HasCheckConstraint("CK_Case_CaseRecord_Route",
                    "[RegistrationRoute] IN ('Dedicated','Public','InsurerDirect')");
                t.HasCheckConstraint("CK_Case_CaseRecord_LossKind",
                    "[LossKind] IS NULL OR [LossKind] IN ('Financial','Bodily','Both')");
                t.HasCheckConstraint("CK_Case_CaseRecord_DraftNotRegistered",
                    "[State] <> 'Draft' OR [RegisteredAt] IS NULL");
                t.HasCheckConstraint("CK_Case_CaseRecord_RegistrantMobile",
                    "[RegistrantMobile] IS NULL OR [RegistrantMobile] LIKE '09[0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9]'");
            });
        });

        modelBuilder.Entity<CaseVehicle>(vehicle =>
        {
            vehicle.HasKey(x => new { x.OwnerTenantId, x.CaseId, x.VehicleId });
            vehicle.Property(x => x.VehicleId).ValueGeneratedNever();
            vehicle.Property(x => x.VehicleModel).HasMaxLength(100);
            // The composite key ties every vehicle to a case of the same tenant (K-02).
            vehicle.HasOne<CaseRecord>().WithMany().HasForeignKey(x => new { x.OwnerTenantId, x.CaseId })
                .OnDelete(DeleteBehavior.Restrict);
            vehicle.HasIndex(x => new { x.OwnerTenantId, x.CaseId, x.Position });
            vehicle.ToTable(t => t.HasCheckConstraint(
                "CK_Case_CaseVehicle_Shape", "[Position] BETWEEN 1 AND 10 AND LEN([VehicleModel]) > 0"));
        });

        modelBuilder.Entity<CaseParty>(party =>
        {
            party.HasKey(x => new { x.OwnerTenantId, x.CaseId, x.PartyId });
            party.Property(x => x.PartyId).ValueGeneratedNever();
            party.Property(x => x.FullName).HasMaxLength(200);
            party.Property(x => x.Mobile).HasMaxLength(11).IsUnicode(false);
            party.Property(x => x.Side).IsCode();
            party.HasOne<CaseRecord>().WithMany().HasForeignKey(x => new { x.OwnerTenantId, x.CaseId })
                .OnDelete(DeleteBehavior.Restrict);
            party.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Case_CaseParty_Side",
                    "[Side] IS NULL OR [Side] IN ('InjuredParty','AtFaultParty')");
                t.HasCheckConstraint("CK_Case_CaseParty_Shape",
                    "[Position] BETWEEN 1 AND 20 AND ([VehiclePosition] IS NULL OR [VehiclePosition] BETWEEN 1 AND 2)");
                t.HasCheckConstraint("CK_Case_CaseParty_Mobile",
                    "[Mobile] IS NULL OR [Mobile] LIKE '09[0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9]'");
            });
        });

        modelBuilder.Entity<CasePartyRole>(role =>
        {
            role.HasKey(x => new { x.OwnerTenantId, x.CaseId, x.PartyId, x.Role });
            role.Property(x => x.Role).IsCode();
            role.HasOne<CaseParty>().WithMany().HasForeignKey(x => new { x.OwnerTenantId, x.CaseId, x.PartyId })
                .OnDelete(DeleteBehavior.Restrict);
            role.ToTable(t => t.HasCheckConstraint("CK_Case_CasePartyRole_Role",
                "[Role] IN ('Driver','Owner','Injured','Pedestrian','PropertyOwner','Representative')"));
        });

        modelBuilder.Entity<PersonalCaseGrant>(grant =>
        {
            grant.HasKey(x => new { x.OwnerTenantId, x.CaseId, x.GrantId });
            // Party rows are replaced on edit. The historical grant retains its original party reference.
            grant.HasOne<CaseRecord>().WithMany().HasForeignKey(x => new { x.OwnerTenantId, x.CaseId })
                .OnDelete(DeleteBehavior.Restrict);
            grant.HasIndex(x => new { x.OwnerTenantId, x.CaseId, x.PartyId })
                .IsUnique().HasFilter("[RevokedAt] IS NULL");
            grant.HasIndex(x => new { x.OwnerTenantId, x.EvidenceId }).IsUnique();
            grant.HasIndex(x => new { x.OwnerTenantId, x.AccountId, x.CaseId });
            grant.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Case_PersonalCaseGrant_Expiry", "[ExpiresAt] > [EffectiveFrom]");
                t.HasCheckConstraint("CK_Case_PersonalCaseGrant_Revocation",
                    "([RevokedAt] IS NULL OR [RevokedAt] >= [EffectiveFrom]) " +
                    "AND ([RevocationReference] IS NULL OR [RevokedAt] IS NOT NULL)");
            });
        });

        modelBuilder.Entity<CaseInsurancePolicy>(policy =>
        {
            policy.HasKey(x => new { x.OwnerTenantId, x.CaseId, x.Side, x.Coverage });
            policy.Property(x => x.Side).IsCode();
            policy.Property(x => x.Coverage).IsCode();
            policy.Property(x => x.InsurerName).HasMaxLength(200);
            policy.Property(x => x.PolicyNumber).HasMaxLength(100);
            policy.HasOne<CaseRecord>().WithMany().HasForeignKey(x => new { x.OwnerTenantId, x.CaseId })
                .OnDelete(DeleteBehavior.Restrict);
            policy.ToTable(t => t.HasCheckConstraint("CK_Case_CaseInsurancePolicy_Slot",
                "[Side] IN ('InjuredParty','AtFaultParty') AND [Coverage] IN ('ThirdParty','Body')"));
        });

        modelBuilder.Entity<CaseReview>(review =>
        {
            review.HasKey(x => new { x.OwnerTenantId, x.CaseId });
            review.Property(x => x.Note).HasMaxLength(500);
            review.HasOne<CaseRecord>().WithMany().HasForeignKey(x => new { x.OwnerTenantId, x.CaseId })
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<CaseDuplicate>(duplicate =>
        {
            duplicate.HasKey(x => new { x.OwnerTenantId, x.CaseId });
            duplicate.Property(x => x.Reason).HasMaxLength(500);
            // Both ends belong to the same tenant.
            duplicate.HasOne<CaseRecord>().WithMany().HasForeignKey(x => new { x.OwnerTenantId, x.CaseId })
                .OnDelete(DeleteBehavior.Restrict);
            duplicate.HasOne<CaseRecord>().WithMany()
                .HasForeignKey(x => new { x.OwnerTenantId, x.OriginalCaseId })
                .OnDelete(DeleteBehavior.Restrict);
            duplicate.ToTable(t => t.HasCheckConstraint(
                "CK_Case_CaseDuplicate_NotItself", "[CaseId] <> [OriginalCaseId]"));
        });

        modelBuilder.Entity<CaseHistory>(history =>
        {
            history.HasKey(x => new { x.OwnerTenantId, x.CaseId, x.ChangeId });
            history.Property(x => x.ChangeId).ValueGeneratedNever();
            history.Property(x => x.ChangeKind).IsCode(64);
            history.Property(x => x.BeforeState).IsCode();
            history.Property(x => x.AfterState).IsCode();
            history.Property(x => x.DecisionReason).HasMaxLength(500);
            // The composite key ties every history row to a case of the same tenant (K-02).
            history.HasOne<CaseRecord>().WithMany().HasForeignKey(x => new { x.OwnerTenantId, x.CaseId });
            history.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Case_CaseHistory_States",
                    $"[AfterState] IN {States} AND ([BeforeState] IS NULL OR [BeforeState] IN {States})");
                t.HasCheckConstraint("CK_Case_CaseHistory_Reopen", """
                    [ChangeKind] <> 'CaseReopened' OR ([BeforeState] IS NOT NULL AND [BeforeState] = 'Closed'
                        AND [AfterState] = 'Open' AND [DecisionReason] IS NOT NULL AND LEN([DecisionReason]) > 0)
                    """);
            });
        });

        // Every read of tenant data is limited to the current tenant (AC-T032-03).
        modelBuilder.Entity<CaseRecord>().HasQueryFilter(
            TenantIsolation.FilterName, x => x.OwnerTenantId == CurrentTenantId);
        modelBuilder.Entity<CaseHistory>().HasQueryFilter(
            TenantIsolation.FilterName, x => x.OwnerTenantId == CurrentTenantId);
        modelBuilder.Entity<CaseVehicle>().HasQueryFilter(
            TenantIsolation.FilterName, x => x.OwnerTenantId == CurrentTenantId);

        modelBuilder.Entity<CaseParty>().HasQueryFilter(
            TenantIsolation.FilterName, x => x.OwnerTenantId == CurrentTenantId);
        modelBuilder.Entity<CasePartyRole>().HasQueryFilter(
            TenantIsolation.FilterName, x => x.OwnerTenantId == CurrentTenantId);
        modelBuilder.Entity<PersonalCaseGrant>().HasQueryFilter(
            TenantIsolation.FilterName, x => x.OwnerTenantId == CurrentTenantId);
        modelBuilder.Entity<CaseInsurancePolicy>().HasQueryFilter(
            TenantIsolation.FilterName, x => x.OwnerTenantId == CurrentTenantId);

        modelBuilder.Entity<CaseReview>().HasQueryFilter(
            TenantIsolation.FilterName, x => x.OwnerTenantId == CurrentTenantId);

        modelBuilder.Entity<CaseDuplicate>().HasQueryFilter(
            TenantIsolation.FilterName, x => x.OwnerTenantId == CurrentTenantId);

        modelBuilder.ApplyModuleConventions(TablePrefix);
    }
}

internal sealed class CaseDbContextFactory : IDesignTimeDbContextFactory<CaseDbContext>
{
    public CaseDbContext CreateDbContext(string[] args) =>
        CaseDbContext.Create(ModulePersistence.DesignTimeConnectionString);
}
