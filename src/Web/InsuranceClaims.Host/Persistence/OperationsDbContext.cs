using System.Data.Common;
using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Shared.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace InsuranceClaims.Host.Persistence;

// Records the coordinating host writes in the same transaction as an effect
// (docs/tasks/TASK-025-DATA_DICTIONARY.md, L24-24 and L24-25).

/// <summary>Idempotency receipt: one per scoped key, written together with the effect it describes.</summary>
internal sealed class TechnicalReceipt
{
    public Guid ReceiptId { get; set; }
    public required string OperationCode { get; set; }
    public int ContractVersion { get; set; }
    public Guid ActorAccountId { get; set; }
    public Guid? OwnerTenantId { get; set; }
    public Guid ActingOrganizationId { get; set; }

    /// <summary>The target resource, or the creation scope when the resource does not exist yet.</summary>
    public required string ResourceScope { get; set; }

    public required string IdempotencyKey { get; set; }

    /// <summary>Digest of the effective request content. A different value for the same key is a conflict.</summary>
    public required byte[] Fingerprint { get; set; }

    public required string EffectKind { get; set; }
    public Guid EffectId { get; set; }
    public required string EffectVersion { get; set; }
    public DateTimeOffset RecordedAt { get; set; }
}

/// <summary>Intent to publish, committed with the effect. Carries references only, no payload.</summary>
internal sealed class OutboxEvent
{
    public Guid EventId { get; set; }
    public Guid? OwnerTenantId { get; set; }
    public required string SourceKind { get; set; }
    public Guid SourceId { get; set; }
    public long StreamVersion { get; set; }
    public required string EventType { get; set; }
    public required string DeliveryIntentCode { get; set; }
    public required string DispatchState { get; set; }
    public DateTimeOffset? NextEligibleAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

internal sealed class OperationsDbContext(
    DbContextOptions<OperationsDbContext> options, ICurrentTenant? currentTenant) : DbContext(options)
{
    internal const string TablePrefix = "Ops_";

    public DbSet<TechnicalReceipt> TechnicalReceipts => Set<TechnicalReceipt>();
    public DbSet<OutboxEvent> OutboxEvents => Set<OutboxEvent>();

    /// <summary>Null without a tenant; no receipt is visible then.</summary>
    private Guid? CurrentTenantId => currentTenant?.Context?.TenantId;

    internal static OperationsDbContext Create(string connectionString, ICurrentTenant? tenant = null) =>
        new(ModulePersistence.Options<OperationsDbContext>(connectionString, TablePrefix), tenant);

    internal static OperationsDbContext Create(DbConnection connection, ICurrentTenant? tenant = null) =>
        new(ModulePersistence.Options<OperationsDbContext>(connection, TablePrefix), tenant);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<TechnicalReceipt>(receipt =>
        {
            receipt.HasKey(x => x.ReceiptId);
            receipt.Property(x => x.OperationCode).IsCode(64);
            // Binary collation: keys that differ only in letter case are different keys.
            receipt.Property(x => x.ResourceScope).IsCode(128).UseCollation("Latin1_General_100_BIN2");
            receipt.Property(x => x.IdempotencyKey).IsCode(128).UseCollation("Latin1_General_100_BIN2");
            receipt.Property(x => x.Fingerprint).IsDigest();
            receipt.Property(x => x.EffectKind).IsCode(64);
            receipt.Property(x => x.EffectVersion).IsCode(64);
            receipt.HasIndex(x => new
            {
                x.OwnerTenantId,
                x.ActorAccountId,
                x.ActingOrganizationId,
                x.OperationCode,
                x.ContractVersion,
                x.ResourceScope,
                x.IdempotencyKey,
            }).IsUnique().HasFilter(null).HasDatabaseName("UX_Ops_TechnicalReceipt_ScopedKey");
        });

        modelBuilder.Entity<OutboxEvent>(outbox =>
        {
            outbox.HasKey(x => x.EventId);
            outbox.Property(x => x.SourceKind).IsCode(64);
            outbox.Property(x => x.EventType).IsCode(128);
            outbox.Property(x => x.DeliveryIntentCode).IsCode(64);
            outbox.Property(x => x.DispatchState).IsCode();
            outbox.HasIndex(x => new { x.SourceKind, x.SourceId, x.StreamVersion, x.EventType }).IsUnique();
            outbox.HasIndex(x => new { x.DispatchState, x.NextEligibleAt });
            outbox.ToTable(t => t.HasCheckConstraint(
                "CK_Ops_OutboxEvent_DispatchState",
                "[DispatchState] IN ('Pending','Dispatched','Unknown','Failed')"));
        });

        // The outbox has no filter: only the dispatcher reads it, across tenants, and no API does.
        modelBuilder.Entity<TechnicalReceipt>().HasQueryFilter(
            TenantIsolation.FilterName,
            x => CurrentTenantId != null && x.OwnerTenantId == CurrentTenantId);

        modelBuilder.ApplyModuleConventions(TablePrefix);
    }
}

internal sealed class OperationsDbContextFactory : IDesignTimeDbContextFactory<OperationsDbContext>
{
    public OperationsDbContext CreateDbContext(string[] args) =>
        OperationsDbContext.Create(ModulePersistence.DesignTimeConnectionString);
}
