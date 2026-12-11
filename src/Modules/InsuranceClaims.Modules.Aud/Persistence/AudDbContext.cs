using System.Data.Common;
using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Shared.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace InsuranceClaims.Modules.Aud.Persistence;

/// <summary>
/// One audit record (docs/21-API_AUDIT_ARCHITECTURE.md). It has no foreign keys: evidence must
/// be recordable for unknown targets and must never constrain the owner of the data.
/// </summary>
internal sealed class AuditEnvelope
{
    public Guid AuditEventId { get; set; }
    public required string AuditKind { get; set; }
    public required string EvidenceClass { get; set; }
    public Guid OperationId { get; set; }
    public Guid AttemptId { get; set; }
    public Guid? ActorAccountId { get; set; }
    public string? ServiceActor { get; set; }
    public Guid? OwnerTenantId { get; set; }
    public Guid? ActingOrganizationId { get; set; }
    public string? ResourceKind { get; set; }
    public Guid? ResourceId { get; set; }
    public string? ResourceVersion { get; set; }
    public required string ActionCode { get; set; }
    public string? OutcomeCode { get; set; }
    public required string EvidencePolicyVersion { get; set; }
    public required string CorrelationId { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
}

internal sealed class AudDbContext(DbContextOptions<AudDbContext> options, ICurrentTenant? currentTenant)
    : DbContext(options)
{
    internal const string TablePrefix = "Aud_";
    internal const string AppendOnlyTrigger = "TR_Aud_AuditEnvelope_AppendOnly";

    public DbSet<AuditEnvelope> AuditEnvelopes => Set<AuditEnvelope>();

    /// <summary>Null without a tenant; reads then return nothing.</summary>
    private Guid? CurrentTenantId => currentTenant?.Context?.TenantId;

    internal static AudDbContext Create(string connectionString, ICurrentTenant? tenant = null) =>
        new(ModulePersistence.Options<AudDbContext>(connectionString, TablePrefix), tenant);

    internal static AudDbContext Create(DbConnection connection, ICurrentTenant? tenant = null) =>
        new(ModulePersistence.Options<AudDbContext>(connection, TablePrefix), tenant);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<AuditEnvelope>(audit =>
        {
            audit.HasKey(x => x.AuditEventId);
            audit.Property(x => x.AuditKind).IsCode(64);
            audit.Property(x => x.EvidenceClass).IsCode(1);
            audit.Property(x => x.ServiceActor).IsCode(64);
            audit.Property(x => x.ResourceKind).IsCode(64);
            audit.Property(x => x.ResourceVersion).IsCode(64);
            audit.Property(x => x.ActionCode).IsCode(64);
            audit.Property(x => x.OutcomeCode).IsCode(64);
            audit.Property(x => x.EvidencePolicyVersion).IsCode();
            audit.Property(x => x.CorrelationId).IsCode(64);
            audit.HasIndex(x => new { x.OwnerTenantId, x.OccurredAt });
            audit.HasIndex(x => x.OperationId);
            audit.ToTable(t =>
            {
                t.HasTrigger(AppendOnlyTrigger);
                t.HasCheckConstraint("CK_Aud_AuditEnvelope_Class", "[EvidenceClass] IN ('A','B','C')");
                t.HasCheckConstraint("CK_Aud_AuditEnvelope_Actor",
                    "[ActorAccountId] IS NOT NULL OR [ServiceActor] IS NOT NULL");
                t.HasCheckConstraint("CK_Aud_AuditEnvelope_Outcome",
                    "[EvidenceClass] <> 'C' OR [OutcomeCode] IS NOT NULL");
            });
        });

        // A read sees only the current tenant; records that belong to no tenant are never visible here.
        modelBuilder.Entity<AuditEnvelope>().HasQueryFilter(
            TenantIsolation.FilterName,
            x => CurrentTenantId != null && x.OwnerTenantId == CurrentTenantId);

        modelBuilder.ApplyModuleConventions(TablePrefix);
    }
}

internal sealed class AudDbContextFactory : IDesignTimeDbContextFactory<AudDbContext>
{
    public AudDbContext CreateDbContext(string[] args) =>
        AudDbContext.Create(ModulePersistence.DesignTimeConnectionString);
}
