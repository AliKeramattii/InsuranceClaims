using Microsoft.Extensions.DependencyInjection;

namespace InsuranceClaims.Modules.Asm;

/// <summary>
/// Composition entry point of the module that owns assessment turns, assignments and reports.
/// Other modules may only use public types from the <c>Contracts</c> namespace of this assembly.
/// </summary>
public static class AsmModule
{
    public static IServiceCollection AddAsmModule(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services;
    }
}
