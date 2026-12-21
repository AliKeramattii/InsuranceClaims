using System.Data.Common;
using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Shared.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace InsuranceClaims.Modules.Clm.Persistence;

internal sealed partial class ClmDbContext(DbContextOptions<ClmDbContext> options, ICurrentTenant? currentTenant) : DbContext(options)
{
    internal const string TablePrefix = "Clm_";

    public DbSet<ClaimRequest> Requests => Set<ClaimRequest>();
    public DbSet<ClaimVersion> Versions => Set<ClaimVersion>();
    public DbSet<ClaimDraftItem> DraftItems => Set<ClaimDraftItem>();

    private Guid? CurrentTenantId => currentTenant?.Context?.TenantId;

    internal static ClmDbContext Create(string connectionString, ICurrentTenant? tenant = null) =>
        new(ModulePersistence.Options<ClmDbContext>(connectionString, TablePrefix), tenant);

    internal static ClmDbContext Create(DbConnection connection, ICurrentTenant tenant) =>
        new(ModulePersistence.Options<ClmDbContext>(connection, TablePrefix), tenant);

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        CheckChanges();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        CheckChanges();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void CheckChanges()
    {
        TenantIsolation.EnsureWritesStayInTenant(ChangeTracker, CurrentTenantId);
        if (ChangeTracker.Entries().Any(entry => (entry.State is EntityState.Modified or EntityState.Deleted)
            && (entry.Entity is RecipientAllocation or ClaimAmountDecision or ClaimPaymentVersion or ClaimPaymentDiscrepancy or ClaimPaymentDiscrepancyResolution
                or ClaimPaymentDiscrepancyInvestigation
                or ClaimReferral or ClaimReviewEvent or ClaimObjection or ClaimObjectionReview or ClaimDisposition)))
        {
            throw new InvalidOperationException("Claim referrals and financial history are append-only.");
        }
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ClaimRequest>(request =>
        {
            request.HasKey(x => new { x.OwnerTenantId, x.CaseId, x.RequestId });
            request.Property(x => x.State).IsCode();
            request.Property(x => x.CancellationReason).HasMaxLength(500);
            request.Property(x => x.ReplacementReason).HasMaxLength(500);
            request.HasOne<ClaimRequest>().WithMany()
                .HasForeignKey(x => new { x.OwnerTenantId, x.CaseId, RequestId = x.ReplacesRequestId });
            request.Property(x => x.RowVersion).IsRowVersion();
            request.HasIndex(x => new { x.OwnerTenantId, x.CaseId, x.CreatedAt, x.RequestId })
                .IsDescending(false, false, true, false);
            request.HasQueryFilter(TenantIsolation.FilterName, x => x.OwnerTenantId == CurrentTenantId);
            request.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Clm_ClaimRequest_State", """
                    [State] IN ('Draft','Cancelled','Submitted','UnderReview','Accepted','RequiresCorrection',
                        'AwaitingReassessment','CorrectableRejection','FinalRejection','Revising')
                    """);
                t.HasCheckConstraint("CK_Clm_ClaimRequest_Cancellation", """
                    ([State] <> 'Cancelled' AND [CancellationReason] IS NULL)
                    OR ([State] = 'Cancelled' AND [CancellationReason] IS NOT NULL AND LEN([CancellationReason]) > 0)
                    """);
                t.HasCheckConstraint("CK_Clm_ClaimRequest_Replacement", """
                    ([ReplacesRequestId] IS NULL AND [ReplacementReason] IS NULL)
                    OR ([ReplacesRequestId] IS NOT NULL AND [ReplacesRequestId] <> [RequestId]
                        AND [ReplacementReason] IS NOT NULL AND LEN([ReplacementReason]) > 0)
                    """);
            });
        });

        modelBuilder.Entity<ClaimVersion>(version =>
        {
            version.HasKey(x => new { x.OwnerTenantId, x.CaseId, x.RequestId, x.VersionNumber });
            version.Property(x => x.VersionNumber).ValueGeneratedNever();
            version.Property(x => x.ClaimKind).IsCode();
            version.Property(x => x.PolicySide).IsCode();
            version.Property(x => x.PolicyCoverage).IsCode();
            version.Property(x => x.RevisionReason).HasMaxLength(500);
            version.HasIndex(x => x.InsurerOrganizationId);
            version.HasOne<ClaimRequest>().WithMany()
                .HasForeignKey(x => new { x.OwnerTenantId, x.CaseId, x.RequestId });
            version.HasQueryFilter(TenantIsolation.FilterName, x => x.OwnerTenantId == CurrentTenantId);
            version.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Clm_ClaimVersion_Number", "[VersionNumber] > 0");
                t.HasCheckConstraint("CK_Clm_ClaimVersion_RevisionReason", """
                    ([VersionNumber] = 1 AND [RevisionReason] IS NULL)
                    OR ([VersionNumber] > 1 AND [RevisionReason] IS NOT NULL AND LEN([RevisionReason]) > 0)
                    """);
                t.HasCheckConstraint("CK_Clm_ClaimVersion_Kind", "[ClaimKind] IN ('Financial','Bodily')");
                t.HasCheckConstraint("CK_Clm_ClaimVersion_PolicySlot", """
                    ([PolicySide] IS NULL AND [PolicyCoverage] IS NULL)
                    OR ([PolicySide] IS NOT NULL AND [PolicySide] IN ('InjuredParty','AtFaultParty')
                        AND [PolicyCoverage] IS NOT NULL AND [PolicyCoverage] IN ('ThirdParty','Body'))
                    """);
                t.HasCheckConstraint("CK_Clm_ClaimVersion_ReportReference", """
                    ([AssessmentAssignmentId] IS NULL AND [AssessmentReportVersion] IS NULL)
                    OR ([AssessmentAssignmentId] IS NOT NULL AND [AssessmentReportVersion] IS NOT NULL
                        AND [AssessmentReportVersion] > 0 AND [ClaimKind] IS NOT NULL AND [ClaimKind] = 'Financial')
                    """);
            });
        });

        ConfigureFinancialModel(modelBuilder);
        ConfigureDiscrepancyResolution(modelBuilder);
        ConfigureReferralModel(modelBuilder);
        ConfigureObjectionModel(modelBuilder);
        ConfigureClaimDisposition(modelBuilder);
        modelBuilder.Entity<ClaimDraftItem>(item =>
        {
            item.HasKey(x => new { x.OwnerTenantId, x.CaseId, x.RequestId, x.ClaimVersionNumber, x.ItemId });
            item.Property(x => x.ItemId).ValueGeneratedNever();
            item.Property(x => x.Description).HasMaxLength(500);
            item.HasOne<ClaimVersion>().WithMany()
                .HasForeignKey(x => new { x.OwnerTenantId, x.CaseId, x.RequestId, x.ClaimVersionNumber });
            item.HasQueryFilter(TenantIsolation.FilterName, x => x.OwnerTenantId == CurrentTenantId);
            item.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Clm_ClaimDraftItem_Position", "[Position] > 0");
                t.HasCheckConstraint("CK_Clm_ClaimDraftItem_Description", "LEN([Description]) > 0");
            });
        });
        modelBuilder.ApplyModuleConventions(TablePrefix);
    }
}

internal sealed class ClmDbContextFactory : IDesignTimeDbContextFactory<ClmDbContext>
{
    public ClmDbContext CreateDbContext(string[] args) => ClmDbContext.Create(ModulePersistence.DesignTimeConnectionString);
}
