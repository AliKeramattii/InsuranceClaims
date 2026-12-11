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
        return services;
    }
}
