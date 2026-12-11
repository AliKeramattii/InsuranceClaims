using System.Security.Claims;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace InsuranceClaims.Modules.Org.Tenancy;

/// <summary>
/// Succeeds only for a valid brokerage membership, signed in strongly enough, that holds the
/// operation now. Anything else leaves the requirement unmet.
/// </summary>
internal sealed class TenantPermissionHandler(IServiceProvider services)
    : AuthorizationHandler<TenantPermissionRequirement>
{
    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context, TenantPermissionRequirement requirement)
    {
        ClaimsPrincipal user = context.User;
        if (user.Identity?.IsAuthenticated != true)
        {
            return;
        }

        CancellationToken cancellationToken =
            (context.Resource as HttpContext)?.RequestAborted ?? CancellationToken.None;

        // Data services are resolved only here, never for an anonymous caller.
        if (!Guid.TryParse(user.FindFirstValue(SessionClaimTypes.AccountId), out Guid accountId)
            || !Guid.TryParse(user.FindFirstValue(SessionClaimTypes.MembershipId), out Guid membershipId)
            || !await services.GetRequiredService<TenantContextAccessor>()
                .EstablishAsync(accountId, membershipId, cancellationToken))
        {
            Refuse("tenant_context_unavailable");
            return;
        }

        MembershipAuthority authority = await services.GetRequiredService<MembershipAuthorityReader>()
            .ReadAsync(membershipId, cancellationToken);
        if (authority.RequiresMfa && user.FindFirstValue(SessionClaimTypes.AuthLevel) != AuthLevels.Mfa)
        {
            Refuse("mfa_required");
        }
        else if (!authority.Allows(requirement.Operation))
        {
            Refuse("permission_denied");
        }
        else
        {
            context.Succeed(requirement);
        }

        void Refuse(string code) => context.Fail(new AuthorizationFailureReason(this, code));
    }
}
