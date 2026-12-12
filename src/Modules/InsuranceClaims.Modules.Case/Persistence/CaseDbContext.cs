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

    public DbSet<CaseRecord> CaseRecords => Set<CaseRecord>();
    public DbSet<CaseHistory> CaseHistory => Set<CaseHistory>();
    public DbSet<CaseVehicle> CaseVehicles => Set<CaseVehicle>();

    /// <summary>Null until a tenant is established; queries then return nothing and saves are refused.</summary>
    private Guid? CurrentTenantId => currentTenant?.Context?.TenantId;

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
        modelBuilder.Entity<CaseRecord>(record =>
        {
            record.HasKey(x => new { x.OwnerTenantId, x.CaseId });
            record.Property(x => x.CaseId).ValueGeneratedNever();
            record.Property(x => x.RegistrationRoute).IsCode();
            record.Property(x => x.State).IsCode();
            record.Property(x => x.AccidentKind).IsCode(64);
            record.Property(x => x.LossKind).IsCode();
            record.Property(x => x.ManualAddress).HasMaxLength(1000);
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

        modelBuilder.Entity<CaseHistory>(history =>
        {
            history.HasKey(x => new { x.OwnerTenantId, x.CaseId, x.ChangeId });
            history.Property(x => x.ChangeId).ValueGeneratedNever();
            history.Property(x => x.ChangeKind).IsCode(64);
            history.Property(x => x.BeforeState).IsCode();
            history.Property(x => x.AfterState).IsCode();
            // The composite key ties every history row to a case of the same tenant (K-02).
            history.HasOne<CaseRecord>().WithMany().HasForeignKey(x => new { x.OwnerTenantId, x.CaseId });
            history.ToTable(t => t.HasCheckConstraint(
                "CK_Case_CaseHistory_States",
                $"[AfterState] IN {States} AND ([BeforeState] IS NULL OR [BeforeState] IN {States})"));
        });

        // Every read of tenant data is limited to the current tenant (AC-T032-03).
        modelBuilder.Entity<CaseRecord>().HasQueryFilter(
            TenantIsolation.FilterName, x => x.OwnerTenantId == CurrentTenantId);
        modelBuilder.Entity<CaseHistory>().HasQueryFilter(
            TenantIsolation.FilterName, x => x.OwnerTenantId == CurrentTenantId);
        modelBuilder.Entity<CaseVehicle>().HasQueryFilter(
            TenantIsolation.FilterName, x => x.OwnerTenantId == CurrentTenantId);

        modelBuilder.ApplyModuleConventions(TablePrefix);
    }
}

internal sealed class CaseDbContextFactory : IDesignTimeDbContextFactory<CaseDbContext>
{
    public CaseDbContext CreateDbContext(string[] args) =>
        CaseDbContext.Create(ModulePersistence.DesignTimeConnectionString);
}
