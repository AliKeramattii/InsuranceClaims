using InsuranceClaims.Modules.Iam.Persistence;
using InsuranceClaims.Shared.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace InsuranceClaims.Modules.Iam;

/// <summary>
/// Composition entry point of the module that owns identity, authentication, sessions, revocation and platform roles.
/// Other modules may only use public types from the <c>Contracts</c> namespace of this assembly.
/// </summary>
public static class IamModule
{
    public static IServiceCollection AddIamModule(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddModuleDbContext<IamDbContext>(IamDbContext.TablePrefix);
        return services;
    }

    /// <summary>
    /// Applies the migrations of the tables this module owns. A null target means latest and
    /// "0" reverts them all. Modules this one depends on must be migrated first.
    /// </summary>
    public static Task MigrateIamSchemaAsync(
        string connectionString,
        string? targetMigration = null,
        CancellationToken cancellationToken = default) =>
        ModulePersistence.MigrateAsync(
            IamDbContext.Create(connectionString), targetMigration, cancellationToken);
}
