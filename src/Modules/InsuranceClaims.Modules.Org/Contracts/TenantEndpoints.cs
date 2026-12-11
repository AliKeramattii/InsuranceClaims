using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Tenancy;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;

namespace InsuranceClaims.Modules.Org.Contracts;

public static class TenantEndpoints
{
    /// <summary>
    /// Every endpoint in the group runs only after the backend has established the tenant of the
    /// authenticated session: 401 without authentication, 403 without a currently valid membership
    /// of a brokerage.
    /// </summary>
    public static RouteGroupBuilder RequireTenantContext(this RouteGroupBuilder group)
    {
        ArgumentNullException.ThrowIfNull(group);
        // The gate below answers every anonymous request with 401.
        group.WithMetadata(new RequiresSessionMetadata());
        ((IEndpointConventionBuilder)group).Finally(endpoint =>
            endpoint.RequestDelegate = TenantContextGate.Wrap(endpoint.RequestDelegate!));
        return group;
    }
}
