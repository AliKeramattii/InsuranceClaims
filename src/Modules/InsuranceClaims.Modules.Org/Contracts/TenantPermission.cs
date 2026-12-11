using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;

namespace InsuranceClaims.Modules.Org.Contracts;

/// <summary>The session's membership must currently hold this operation.</summary>
public sealed class TenantPermissionRequirement(TenantOperation operation) : IAuthorizationRequirement
{
    public TenantOperation Operation { get; } = operation;
}

public static class TenantPermissionEndpoints
{
    /// <summary>
    /// The policy of a tenant endpoint: 401 without a session; 403 without a valid brokerage
    /// membership, without the second factor where the membership requires it, or without the
    /// operation. Which resource it then reaches is limited to the tenant by the data layer.
    /// </summary>
    public static TBuilder RequirePermission<TBuilder>(this TBuilder builder, TenantOperation operation)
        where TBuilder : IEndpointConventionBuilder
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(operation);
        return builder.RequireAuthorization(new AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser()
            .AddRequirements(new TenantPermissionRequirement(operation))
            .Build());
    }
}
