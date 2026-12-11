using System.Security.Claims;
using InsuranceClaims.Modules.Iam.Contracts;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace InsuranceClaims.Modules.Org.Tenancy;

/// <summary>
/// Establishes the tenant from the authenticated principal only. Route values, query, headers and
/// body are never consulted. It wraps the whole endpoint rather than being an endpoint filter:
/// filters run after the handler's parameters are resolved, which would read the body and create
/// data services for a caller who has not been admitted.
/// </summary>
internal static class TenantContextGate
{
    internal static RequestDelegate Wrap(RequestDelegate endpoint) => async http =>
    {
        if (http.User.Identity?.IsAuthenticated != true)
        {
            await RefuseAsync(http, StatusCodes.Status401Unauthorized, "authentication_required");
            return;
        }

        if (!Guid.TryParse(http.User.FindFirstValue(SessionClaimTypes.AccountId), out Guid accountId)
            || !Guid.TryParse(http.User.FindFirstValue(SessionClaimTypes.MembershipId), out Guid membershipId)
            || !await http.RequestServices.GetRequiredService<TenantContextAccessor>()
                .EstablishAsync(accountId, membershipId, http.RequestAborted))
        {
            await RefuseAsync(http, StatusCodes.Status403Forbidden, "tenant_context_unavailable");
            return;
        }

        await endpoint(http);
    };

    private static Task RefuseAsync(HttpContext http, int status, string code) =>
        Results.Problem(statusCode: status, extensions: [new("code", code)]).ExecuteAsync(http);
}
