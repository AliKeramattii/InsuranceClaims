using Microsoft.Extensions.DependencyInjection;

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
        return services;
    }
}
