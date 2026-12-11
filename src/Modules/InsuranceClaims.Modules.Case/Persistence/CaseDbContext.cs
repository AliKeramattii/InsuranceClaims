using System.Data.Common;
using InsuranceClaims.Shared.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace InsuranceClaims.Modules.Case.Persistence;

internal sealed class CaseDbContext(DbContextOptions<CaseDbContext> options) : DbContext(options)
{
    internal const string TablePrefix = "Case_";

    private const string States = "('Draft','Open','DestinationReview','Duplicate','Cancelled','Closed')";

    public DbSet<CaseRecord> CaseRecords => Set<CaseRecord>();
    public DbSet<CaseHistory> CaseHistory => Set<CaseHistory>();

    internal static CaseDbContext Create(string connectionString) =>
        new(ModulePersistence.Options<CaseDbContext>(connectionString, TablePrefix));

    internal static CaseDbContext Create(DbConnection connection) =>
        new(ModulePersistence.Options<CaseDbContext>(connection, TablePrefix));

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
            });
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

        modelBuilder.ApplyModuleConventions(TablePrefix);
    }
}

internal sealed class CaseDbContextFactory : IDesignTimeDbContextFactory<CaseDbContext>
{
    public CaseDbContext CreateDbContext(string[] args) =>
        CaseDbContext.Create(ModulePersistence.DesignTimeConnectionString);
}
