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
        return services;
    }
}
