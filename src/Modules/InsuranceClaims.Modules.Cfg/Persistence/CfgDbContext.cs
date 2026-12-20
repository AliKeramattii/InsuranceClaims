using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Shared.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace InsuranceClaims.Modules.Cfg.Persistence;

internal sealed class CfgDbContext(DbContextOptions<CfgDbContext> options, ICurrentTenant? currentTenant) : DbContext(options)
{
    internal const string TablePrefix = "Cfg_";

    public DbSet<BrandProfile> Profiles => Set<BrandProfile>();
    public DbSet<BrandPublication> Publications => Set<BrandPublication>();
    public DbSet<FeatureRevision> FeatureRevisions => Set<FeatureRevision>();

    private Guid? BrandTenantId { get; init; }
    private Guid? CurrentTenantId => BrandTenantId ?? currentTenant?.Context?.TenantId;

    internal static CfgDbContext ForBrandTenant(DbContextOptions<CfgDbContext> options, Guid tenantId) =>
        new(options, null) { BrandTenantId = tenantId };

    internal static CfgDbContext Create(string connectionString, ICurrentTenant? tenant = null) =>
        new(ModulePersistence.Options<CfgDbContext>(connectionString, TablePrefix), tenant);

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
        foreach (var entry in ChangeTracker.Entries<CatalogRevision>())
        {
            if (entry.State is EntityState.Modified or EntityState.Deleted
                || entry.State == EntityState.Added && entry.Entity.ScopeId != (CurrentTenantId ?? Guid.Empty))
            {
                throw new InvalidOperationException("Catalog history is append-only within its authorized scope.");
            }
        }
        if (ChangeTracker.Entries<BrandPublication>().Any(x => x.State is EntityState.Modified or EntityState.Deleted))
        {
            throw new InvalidOperationException("Brand publication history is append-only.");
        }
        if (ChangeTracker.Entries<FeatureRevision>().Any(x => x.State is EntityState.Modified or EntityState.Deleted))
        {
            throw new InvalidOperationException("Feature history is append-only.");
        }
    }

    public DbSet<CatalogRevision> CatalogRevisions => Set<CatalogRevision>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<CatalogRevision>(entry =>
        {
            entry.HasKey(x => new { x.ScopeId, x.Catalog, x.Revision });
            entry.Property(x => x.Catalog).IsCode(32);
            entry.Property(x => x.Codes).HasMaxLength(512);
            entry.Property(x => x.RowVersion).IsRowVersion();
            entry.ToTable(t => t.HasCheckConstraint("CK_Cfg_CatalogRevision_Version",
                "[Revision] > 0 AND [Publication] > 0 AND [EffectiveFrom] >= [RecordedAt]"));
        });
        modelBuilder.Entity<BrandProfile>(profile =>
        {
            profile.HasKey(x => x.OwnerTenantId);
            profile.HasIndex(x => x.OrganizationId).IsUnique();
            profile.HasQueryFilter(TenantIsolation.FilterName, x => x.OwnerTenantId == CurrentTenantId);
            profile.Property(x => x.DraftPrimaryColor).IsCode(7);
            profile.Property(x => x.DraftAccentColor).IsCode(7);
            profile.Property(x => x.RowVersion).IsRowVersion();
            profile.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Cfg_BrandProfile_Draft", """
                    ([DraftPrimaryColor] IS NULL AND [DraftAccentColor] IS NULL AND [Previewed] = 0)
                    OR ([DraftPrimaryColor] IS NOT NULL AND [DraftAccentColor] IS NOT NULL)
                    """);
                t.HasCheckConstraint("CK_Cfg_BrandProfile_PublishedVersion", "[PublishedVersion] >= 0");
            });
        });

        modelBuilder.Entity<BrandPublication>(publication =>
        {
            publication.HasKey(x => new { x.OwnerTenantId, x.Version });
            publication.HasQueryFilter(TenantIsolation.FilterName, x => x.OwnerTenantId == CurrentTenantId);
            publication.HasOne<BrandProfile>().WithMany().HasForeignKey(x => x.OwnerTenantId);
            publication.Property(x => x.PrimaryColor).IsCode(7);
            publication.Property(x => x.AccentColor).IsCode(7);
            publication.Property(x => x.Action).IsCode();
            publication.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Cfg_BrandPublication_Version", "[Version] > 0");
                t.HasCheckConstraint("CK_Cfg_BrandPublication_Action", """
                    ([Action] IN ('Publish','Reset') AND [RestoredVersion] IS NULL)
                    OR ([Action] = 'Rollback' AND [RestoredVersion] IS NOT NULL
                        AND [RestoredVersion] > 0 AND [RestoredVersion] < [Version])
                    """);
            });
        });

        modelBuilder.Entity<FeatureRevision>(revision =>
        {
            revision.HasKey(x => new { x.ScopeId, x.Feature, x.Revision });
            revision.Property(x => x.Feature).IsCode(32);
            revision.Property(x => x.Reason).IsCode(32);
            revision.Property(x => x.RowVersion).IsRowVersion();
            revision.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Cfg_FeatureRevision_Revision", "[Revision] > 0 AND [RegistryVersion] > 0");
                t.HasCheckConstraint("CK_Cfg_FeatureRevision_Scope", "[Enabled] IS NOT NULL OR [ScopeId] <> '00000000-0000-0000-0000-000000000000'");
            });
        });

        modelBuilder.ApplyModuleConventions(TablePrefix);
    }
}

internal sealed class CfgDbContextFactory : IDesignTimeDbContextFactory<CfgDbContext>
{
    public CfgDbContext CreateDbContext(string[] args) => CfgDbContext.Create(ModulePersistence.DesignTimeConnectionString);
}
