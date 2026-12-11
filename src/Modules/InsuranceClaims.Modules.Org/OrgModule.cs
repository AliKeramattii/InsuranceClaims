using InsuranceClaims.Modules.Org.Persistence;
using InsuranceClaims.Shared.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace InsuranceClaims.Modules.Org;

/// <summary>
/// Composition entry point of the module that owns organizations, tenants, memberships and delegation.
/// Other modules may only use public types from the <c>Contracts</c> namespace of this assembly.
/// </summary>
public static class OrgModule
{
    public static IServiceCollection AddOrgModule(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddModuleDbContext<OrgDbContext>(OrgDbContext.TablePrefix);
        return services;
    }

    /// <summary>
    /// Applies the migrations of the tables this module owns. A null target means latest and
    /// "0" reverts them all. Modules this one depends on must be migrated first.
    /// </summary>
    public static Task MigrateOrgSchemaAsync(
        string connectionString,
        string? targetMigration = null,
        CancellationToken cancellationToken = default) =>
        ModulePersistence.MigrateAsync(
            OrgDbContext.Create(connectionString), targetMigration, cancellationToken);
}
