using InsuranceClaims.Modules.Cfg.Branding;
using InsuranceClaims.Modules.Cfg.Contracts;
using InsuranceClaims.Modules.Cfg.Features;
using InsuranceClaims.Modules.Cfg.Persistence;
using InsuranceClaims.Modules.Org.Contracts;
using InsuranceClaims.Shared.Persistence;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace InsuranceClaims.Modules.Cfg;

/// <summary>
/// Composition entry point of the module that owns branding, settings and approved feature flags.
/// Other modules may only use public types from the <c>Contracts</c> namespace of this assembly.
/// </summary>
public static class CfgModule
{
    public static IServiceCollection AddCfgModule(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddModuleDbContext<CfgDbContext>(CfgDbContext.TablePrefix);
        services.AddScoped<IPublishedBrandColors, PublishedBrandColors>();
        services.AddScoped<IOptionalFeatures, FeatureState>();
        services.AddScoped<IRegistrationCatalog, RegistrationCatalog>();
        services.TryAddSingleton<IOptionalFeatureReadiness, PendingFeatureReadiness>();
        return services;
    }

    public static IEndpointRouteBuilder MapCfgEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        BrandEndpoints.Map(endpoints);
        PlatformBrandEndpoints.Map(endpoints);
        FeatureEndpoints.Map(endpoints);
        CatalogEndpoints.Map(endpoints);
        return endpoints;
    }

    public static Task MigrateCfgSchemaAsync(string connectionString, string? targetMigration = null,
        CancellationToken cancellationToken = default) =>
        ModulePersistence.MigrateAsync(CfgDbContext.Create(connectionString), targetMigration, cancellationToken);
}
