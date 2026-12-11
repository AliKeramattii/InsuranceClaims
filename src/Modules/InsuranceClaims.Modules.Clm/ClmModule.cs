using Microsoft.Extensions.DependencyInjection;

namespace InsuranceClaims.Modules.Clm;

/// <summary>
/// Composition entry point of the module that owns claim requests, amounts, allocations, payments and discrepancies.
/// Other modules may only use public types from the <c>Contracts</c> namespace of this assembly.
/// </summary>
public static class ClmModule
{
    public static IServiceCollection AddClmModule(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services;
    }
}
