using Microsoft.Extensions.DependencyInjection;

namespace InsuranceClaims.Modules.Ntf;

/// <summary>
/// Composition entry point of the module that owns notifications, delivery state and retries.
/// Other modules may only use public types from the <c>Contracts</c> namespace of this assembly.
/// </summary>
public static class NtfModule
{
    public static IServiceCollection AddNtfModule(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services;
    }
}
