using Microsoft.Extensions.DependencyInjection;

namespace InsuranceClaims.Modules.Iam;

/// <summary>
/// Composition entry point of the module that owns identity, authentication, sessions, revocation and platform roles.
/// Other modules may only use public types from the <c>Contracts</c> namespace of this assembly.
/// </summary>
public static class IamModule
{
    public static IServiceCollection AddIamModule(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services;
    }
}
