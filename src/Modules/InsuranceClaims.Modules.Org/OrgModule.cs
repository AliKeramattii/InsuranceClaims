using Microsoft.Extensions.DependencyInjection;

namespace InsuranceClaims.Modules.Org;

/// <summary>
/// Composition entry point of the module that owns organizations, tenants, memberships and delegation.
/// Other modules may only use public types from the <c>Contracts</c> namespace of this assembly.
/// </summary>
public static class OrgModule
{
    public static IServiceCollection AddOrgModule(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services;
    }
}
