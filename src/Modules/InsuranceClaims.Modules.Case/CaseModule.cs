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
        return services;
    }
}
