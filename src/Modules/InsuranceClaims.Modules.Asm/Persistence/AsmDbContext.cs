using System.Data.Common;
using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Shared.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace InsuranceClaims.Modules.Asm.Persistence;

internal sealed class AsmDbContext(DbContextOptions<AsmDbContext> options, ICurrentTenant? currentTenant)
    : DbContext(options)
{
    internal const string TablePrefix = "Asm_";

    public DbSet<BodilyEvent> BodilyEvents => Set<BodilyEvent>();
    public DbSet<AssessmentOffer> Offers => Set<AssessmentOffer>();
    public DbSet<OfferDecline> Declines => Set<OfferDecline>();
    public DbSet<Assignment> Assignments => Set<Assignment>();
    public DbSet<AssignmentProgressChange> AssignmentProgressChanges => Set<AssignmentProgressChange>();
    public DbSet<ReportVersion> ReportVersions => Set<ReportVersion>();
    public DbSet<ReportAttachment> ReportAttachments => Set<ReportAttachment>();

    /// <summary>Null until a tenant is established; queries then return nothing and saves are refused.</summary>
    private Guid? CurrentTenantId => currentTenant?.Context?.TenantId;

    /// <summary>A context without a tenant, for migrations and checks that need none.</summary>
    internal static AsmDbContext Create(string connectionString, ICurrentTenant? tenant = null) =>
        new(ModulePersistence.Options<AsmDbContext>(connectionString, TablePrefix), tenant);

    internal static AsmDbContext Create(DbConnection connection, ICurrentTenant? tenant = null) =>
        new(ModulePersistence.Options<AsmDbContext>(connection, TablePrefix), tenant);

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        CheckChanges();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        CheckChanges();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void CheckChanges()
    {
        TenantIsolation.EnsureWritesStayInTenant(ChangeTracker, CurrentTenantId);
        if (ChangeTracker.Entries<BodilyEvent>().Any(e => e.State is EntityState.Modified or EntityState.Deleted))
            throw new InvalidOperationException("Bodily assessment history is append-only.");
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<BodilyEvent>(item =>
        {
            item.HasKey(x => new { x.OwnerTenantId, x.CaseId, x.Sequence });
            item.HasQueryFilter(TenantIsolation.FilterName, x => x.OwnerTenantId == CurrentTenantId);
            item.HasIndex(x => new { x.OwnerTenantId, x.AuthorityId }).IsUnique();
            item.Property(x => x.Action).IsCode(32);
            item.Property(x => x.State).IsCode(32);
            item.Property(x => x.RowVersion).IsRowVersion();
            item.ToTable(t => t.HasCheckConstraint("CK_Asm_BodilyEvent_State", """
                [Sequence] > 0 AND [ReportVersion] >= 0 AND
                (([State] IN ('Offered','Revoked','Terminated','Declined') AND [AssessorId] IS NULL)
                OR ([State] IN ('Assigned','InProgress','AwaitingDocuments','Submitted','CorrectionRequested','Approved')
                    AND [AssessorId] IS NOT NULL))
                """));
        });
        modelBuilder.Entity<OfferDecline>(decline =>
        {
            decline.HasKey(x => new { x.OwnerTenantId, x.CaseId, x.OfferId, x.AccountId });
            decline.HasOne<AssessmentOffer>().WithMany()
                .HasForeignKey(x => new { x.OwnerTenantId, x.CaseId, x.OfferId });
            decline.Property(x => x.RowVersion).IsRowVersion();
            decline.HasQueryFilter(TenantIsolation.FilterName, x => x.OwnerTenantId == CurrentTenantId);
        });

        modelBuilder.Entity<AssessmentOffer>(offer =>
        {
            offer.HasKey(x => new { x.OwnerTenantId, x.CaseId, x.OfferId });
            offer.Property(x => x.OfferId).ValueGeneratedNever();
            offer.Property(x => x.State).IsCode();
            offer.Property(x => x.RevocationReason).HasMaxLength(500);
            offer.Property(x => x.ReassessmentReason).HasMaxLength(500);
            offer.Property(x => x.IsDirectAssignment).HasDefaultValue(false);
            offer.Property(x => x.ResolutionOutcome).IsCode();
            offer.Property(x => x.ResolutionReason).HasMaxLength(500);
            offer.HasOne<ReportVersion>().WithMany()
                .HasForeignKey(x => new { x.OwnerTenantId, x.CaseId, x.PreviousAssignmentId, x.PreviousReportVersion })
                .OnDelete(DeleteBehavior.NoAction);
            offer.Property(x => x.RowVersion).IsRowVersion();
            // One open offer per case, also between concurrent requests. The foreign key to the case
            // crosses the module boundary, so the migration adds it by hand.
            offer.HasIndex(x => new { x.OwnerTenantId, x.CaseId }).IsUnique()
                .HasFilter("[State] = 'Open'").HasDatabaseName("UX_Asm_AssessmentOffer_OpenPerCase");
            offer.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Asm_AssessmentOffer_State", "[State] IN ('Open','Accepted','Revoked','Expired')");
                t.HasCheckConstraint("CK_Asm_AssessmentOffer_Reassessment", """
                    ([PreviousAssignmentId] IS NULL AND [PreviousReportVersion] IS NULL AND [ReassessmentReason] IS NULL)
                    OR ([PreviousAssignmentId] IS NOT NULL AND [PreviousReportVersion] IS NOT NULL
                        AND [PreviousReportVersion] > 0 AND [ReassessmentReason] IS NOT NULL)
                    """);
                t.HasCheckConstraint("CK_Asm_AssessmentOffer_DirectAssignment",
                    "[IsDirectAssignment] = 0 OR ([State] = 'Accepted' AND [PreviousAssignmentId] IS NOT NULL)");
                t.HasCheckConstraint("CK_Asm_AssessmentOffer_Resolution", """
                    ([ResolutionOutcome] IS NULL AND [ResolutionReason] IS NULL
                        AND [ResolvedAt] IS NULL AND [ResolvedByAccountId] IS NULL)
                    OR ([ResolutionOutcome] IS NOT NULL AND [ResolutionOutcome] IN ('Cancelled','Terminated')
                        AND [ResolutionReason] IS NOT NULL AND LEN([ResolutionReason]) > 0
                        AND [ResolvedAt] IS NOT NULL AND [ResolvedByAccountId] IS NOT NULL AND [State] <> 'Open')
                    """);
            });
        });

        modelBuilder.Entity<Assignment>(assignment =>
        {
            assignment.HasKey(x => new { x.OwnerTenantId, x.CaseId, x.AssignmentId });
            assignment.Property(x => x.AssignmentId).ValueGeneratedNever();
            assignment.Property(x => x.State).IsCode();
            assignment.Property(x => x.ProgressState).IsCode().HasDefaultValue(Assignment.Assigned);
            assignment.Property(x => x.RevocationReason).HasMaxLength(500);
            assignment.Property(x => x.RowVersion).IsRowVersion();
            assignment.HasOne<AssessmentOffer>().WithMany()
                .HasForeignKey(x => new { x.OwnerTenantId, x.CaseId, x.OfferId });
            // An offer is accepted once, and a case has one active assignment (BR-014, BR-075).
            assignment.HasIndex(x => new { x.OwnerTenantId, x.CaseId, x.OfferId }).IsUnique();
            assignment.HasIndex(x => new { x.OwnerTenantId, x.CaseId }).IsUnique()
                .HasFilter("[State] = 'Active'").HasDatabaseName("UX_Asm_Assignment_ActivePerCase");
            assignment.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Asm_Assignment_State", "[State] IN ('Active','Submitted','Completed','Revoked')");
                t.HasCheckConstraint("CK_Asm_Assignment_Progress",
                    "[ProgressState] IN ('Assigned','InProgress','AwaitingDocuments')");
            });
        });

        modelBuilder.Entity<AssignmentProgressChange>(change =>
        {
            change.HasKey(x => new { x.OwnerTenantId, x.CaseId, x.AssignmentId, x.ChangeId });
            change.Property(x => x.ChangeId).ValueGeneratedNever();
            change.Property(x => x.BeforeState).IsCode();
            change.Property(x => x.AfterState).IsCode();
            change.Property(x => x.Reason).HasMaxLength(500);
            change.HasOne<Assignment>().WithMany()
                .HasForeignKey(x => new { x.OwnerTenantId, x.CaseId, x.AssignmentId });
            change.ToTable(t => t.HasCheckConstraint("CK_Asm_AssignmentProgressChange_Transition", """
                ([BeforeState] = 'Assigned' AND [AfterState] = 'InProgress')
                OR (([BeforeState] = 'InProgress' AND [AfterState] = 'AwaitingDocuments'
                     OR [BeforeState] = 'AwaitingDocuments' AND [AfterState] = 'InProgress')
                    AND [Reason] IS NOT NULL AND LEN([Reason]) > 0)
                """));
        });

        modelBuilder.Entity<ReportVersion>(version =>
        {
            version.HasKey(x => new { x.OwnerTenantId, x.CaseId, x.AssignmentId, x.VersionNumber });
            version.Property(x => x.VersionNumber).ValueGeneratedNever();
            version.Property(x => x.State).IsCode();
            version.Property(x => x.Notes).HasMaxLength(4000);
            version.Property(x => x.CorrectionReason).HasMaxLength(500);
            version.HasOne<Assignment>().WithMany()
                .HasForeignKey(x => new { x.OwnerTenantId, x.CaseId, x.AssignmentId });
            version.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Asm_ReportVersion_State",
                    "[State] IN ('Draft','Submitted','Approved','CorrectionRequested')");
                t.HasCheckConstraint("CK_Asm_ReportVersion_Amount",
                    "[EstimatedFinancialAmountRials] IS NULL OR [EstimatedFinancialAmountRials] >= 0");
            });
        });

        modelBuilder.Entity<ReportAttachment>(attachment =>
        {
            attachment.HasKey(x => new
            {
                x.OwnerTenantId,
                x.CaseId,
                x.AssignmentId,
                x.VersionNumber,
                x.DocumentId,
            });
            attachment.Property(x => x.DocumentId).ValueGeneratedNever();
            attachment.HasOne<ReportVersion>().WithMany()
                .HasForeignKey(x => new { x.OwnerTenantId, x.CaseId, x.AssignmentId, x.VersionNumber });
        });

        // Every read of tenant data is limited to the current tenant (AC-T032-03).
        modelBuilder.Entity<AssessmentOffer>().HasQueryFilter(
            TenantIsolation.FilterName, x => x.OwnerTenantId == CurrentTenantId);
        modelBuilder.Entity<Assignment>().HasQueryFilter(
            TenantIsolation.FilterName, x => x.OwnerTenantId == CurrentTenantId);
        modelBuilder.Entity<AssignmentProgressChange>().HasQueryFilter(
            TenantIsolation.FilterName, x => x.OwnerTenantId == CurrentTenantId);
        modelBuilder.Entity<ReportVersion>().HasQueryFilter(
            TenantIsolation.FilterName, x => x.OwnerTenantId == CurrentTenantId);
        modelBuilder.Entity<ReportAttachment>().HasQueryFilter(
            TenantIsolation.FilterName, x => x.OwnerTenantId == CurrentTenantId);

        modelBuilder.ApplyModuleConventions(TablePrefix);
    }
}

internal sealed class AsmDbContextFactory : IDesignTimeDbContextFactory<AsmDbContext>
{
    public AsmDbContext CreateDbContext(string[] args) =>
        AsmDbContext.Create(ModulePersistence.DesignTimeConnectionString);
}
