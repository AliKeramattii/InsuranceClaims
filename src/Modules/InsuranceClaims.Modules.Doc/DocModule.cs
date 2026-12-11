using InsuranceClaims.Modules.Doc.Persistence;
using InsuranceClaims.Shared.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace InsuranceClaims.Modules.Doc;

/// <summary>
/// Composition entry point of the module that owns documents, versions, metadata and delivery control.
/// Other modules may only use public types from the <c>Contracts</c> namespace of this assembly.
/// </summary>
public static class DocModule
{
    public static IServiceCollection AddDocModule(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddModuleDbContext<DocDbContext>(DocDbContext.TablePrefix);
        return services;
    }

    /// <summary>
    /// Applies the migrations of the tables this module owns. A null target means latest and
    /// "0" reverts them all. Modules this one depends on must be migrated first.
    /// </summary>
    public static Task MigrateDocSchemaAsync(
        string connectionString,
        string? targetMigration = null,
        CancellationToken cancellationToken = default) =>
        ModulePersistence.MigrateAsync(
            DocDbContext.Create(connectionString), targetMigration, cancellationToken);
}
