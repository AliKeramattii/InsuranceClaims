using InsuranceClaims.Modules.Case.Persistence;
using InsuranceClaims.Shared.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace InsuranceClaims.Modules.Case;

/// <summary>
/// Composition entry point of the module that owns case ownership and the case lifecycle.
/// Other modules may only use public types from the <c>Contracts</c> namespace of this assembly.
/// </summary>
public static class CaseModule
{
    public static IServiceCollection AddCaseModule(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddModuleDbContext<CaseDbContext>(CaseDbContext.TablePrefix);
        return services;
    }

    /// <summary>
    /// Applies the migrations of the tables this module owns. A null target means latest and
    /// "0" reverts them all. Modules this one depends on must be migrated first.
    /// </summary>
    public static Task MigrateCaseSchemaAsync(
        string connectionString,
        string? targetMigration = null,
        CancellationToken cancellationToken = default) =>
        ModulePersistence.MigrateAsync(
            CaseDbContext.Create(connectionString), targetMigration, cancellationToken);
}
