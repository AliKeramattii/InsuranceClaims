using InsuranceClaims.Modules.Aud.Persistence;
using InsuranceClaims.Shared.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace InsuranceClaims.Modules.Aud;

/// <summary>
/// Composition entry point of the module that owns append-only audit evidence and access to it.
/// Other modules may only use public types from the <c>Contracts</c> namespace of this assembly.
/// </summary>
public static class AudModule
{
    public static IServiceCollection AddAudModule(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddModuleDbContext<AudDbContext>(AudDbContext.TablePrefix);
        return services;
    }

    /// <summary>
    /// Applies the migrations of the tables this module owns. A null target means latest and
    /// "0" reverts them all. Modules this one depends on must be migrated first.
    /// </summary>
    public static Task MigrateAudSchemaAsync(
        string connectionString,
        string? targetMigration = null,
        CancellationToken cancellationToken = default) =>
        ModulePersistence.MigrateAsync(
            AudDbContext.Create(connectionString), targetMigration, cancellationToken);
}
