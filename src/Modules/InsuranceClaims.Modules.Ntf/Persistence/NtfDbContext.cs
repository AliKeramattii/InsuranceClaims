using System.Data.Common;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Ntf.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Shared.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace InsuranceClaims.Modules.Ntf.Persistence;

internal sealed class InAppNotification
{
    public Guid NotificationId { get; init; }
    public Guid OwnerTenantId { get; init; }
    public Guid AccountId { get; init; }
    public Guid? MembershipId { get; init; }
    public Guid EventId { get; init; }
    public required string EventType { get; init; }
    public Guid SourceId { get; init; }
    public DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? ReadAt { get; set; }
    public string? SmsState { get; set; }
    public DateTimeOffset? SmsUpdatedAt { get; set; }
}

internal sealed class NtfDbContext(
    DbContextOptions<NtfDbContext> options, ICurrentTenant? tenant = null, IHttpContextAccessor? request = null)
    : DbContext(options)
{
    internal const string TablePrefix = "Ntf_";

    private Guid? DeliveryTenantId { get; init; }

    internal InAppNotificationRecipient? Recipient => tenant?.Context is { } staff
        ? new(staff.TenantId, staff.AccountId, staff.MembershipId)
        : request?.HttpContext is { } http && PersonalSessionScope.From(http) is { } personal
            ? new(personal.TenantId, personal.AccountId, null)
            : null;

    private Guid? CurrentTenantId => DeliveryTenantId ?? Recipient?.TenantId;

    internal DbSet<InAppNotification> Notifications => Set<InAppNotification>();

    internal static NtfDbContext Create(string connectionString, ICurrentTenant? tenant = null) =>
        new(ModulePersistence.Options<NtfDbContext>(connectionString, TablePrefix), tenant);

    internal static NtfDbContext ForDelivery(DbConnection connection, Guid tenantId) =>
        new(ModulePersistence.Options<NtfDbContext>(connection, TablePrefix)) { DeliveryTenantId = tenantId };

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        TenantIsolation.EnsureWritesStayInTenant(ChangeTracker, DeliveryTenantId);
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        TenantIsolation.EnsureWritesStayInTenant(ChangeTracker, DeliveryTenantId);
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var notification = modelBuilder.Entity<InAppNotification>();
        notification.HasKey(x => x.NotificationId);
        notification.Property(x => x.SmsState).IsCode(16);
        notification.HasIndex(x => new { x.SmsState, x.CreatedAt }).HasFilter("[SmsState] IS NOT NULL");
        notification.ToTable(t => t.HasCheckConstraint("CK_Ntf_InAppNotification_Sms",
            "[SmsState] IN ('Pending','Unknown','Accepted','Delivered','Failed','Suppressed')"));
        notification.Property(x => x.EventType).IsCode(128).UseCollation("Latin1_General_100_BIN2");
        notification.HasIndex(x => new { x.OwnerTenantId, x.EventId, x.AccountId, x.MembershipId })
            .IsUnique().HasFilter(null).HasDatabaseName("UX_Ntf_Notification_EventRecipient");
        notification.HasIndex(x => new { x.OwnerTenantId, x.AccountId, x.MembershipId, x.CreatedAt, x.NotificationId })
            .IsDescending(false, false, false, true, true).IncludeProperties(x => new { x.EventType, x.SourceId, x.ReadAt })
            .HasDatabaseName("IX_Ntf_Notification_Inbox");
        notification.HasQueryFilter(TenantIsolation.FilterName,
            x => CurrentTenantId != null && x.OwnerTenantId == CurrentTenantId);
        notification.ToTable(t => t.HasCheckConstraint(
            "CK_Ntf_InAppNotification_ReadAt", "[ReadAt] >= [CreatedAt]"));
        modelBuilder.ApplyModuleConventions(TablePrefix);
    }
}

internal sealed class NtfDbContextFactory : IDesignTimeDbContextFactory<NtfDbContext>
{
    public NtfDbContext CreateDbContext(string[] args) => NtfDbContext.Create(ModulePersistence.DesignTimeConnectionString);
}
