using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Tenancy;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace InsuranceClaims.Modules.Org.Contracts;

public static class InsurerPermissionEndpoints
{
    /// <summary>Checks current authority for a presentation hint. The write still checks its resource and fresh MFA.</summary>
    public static async Task<bool> AllowsInsurerOperationAsync(this HttpContext http, TenantOperation operation) =>
        (await http.RequestServices.GetRequiredService<IAuthorizationService>().AuthorizeAsync(
            http.User, http, new InsurerPermissionRequirement(operation, RequireFreshMfa: false))).Succeeded;

    /// <summary>
    /// Requires current insurer membership and an explicit held operation. Sensitive actions can
    /// additionally require action-bound MFA evidence. Protected writes require antiforgery.
    /// </summary>
    public static TBuilder RequireInsurerPermission<TBuilder>(
        this TBuilder builder, TenantOperation operation, bool requireFreshMfa = false)
        where TBuilder : IEndpointConventionBuilder
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(operation);
        builder.WithMetadata(new RequiresSessionMetadata());
        return builder.RequireAuthorization(new AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser()
            .AddRequirements(new InsurerPermissionRequirement(operation, requireFreshMfa))
            .Build());
    }
}
