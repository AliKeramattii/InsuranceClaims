using System.Security.Claims;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace InsuranceClaims.Modules.Org.Tenancy;

internal sealed record InsurerPermissionRequirement(TenantOperation Operation, bool RequireFreshMfa)
    : IAuthorizationRequirement;

internal sealed class InsurerPermissionHandler(IServiceProvider services)
    : AuthorizationHandler<InsurerPermissionRequirement>
{
    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context, InsurerPermissionRequirement requirement)
    {
        ClaimsPrincipal user = context.User;
        if (user.Identity?.IsAuthenticated != true || context.Resource is not HttpContext http)
        {
            return;
        }

        if (!Guid.TryParse(user.FindFirstValue(SessionClaimTypes.AccountId), out Guid accountId)
            || !Guid.TryParse(user.FindFirstValue(SessionClaimTypes.MembershipId), out Guid membershipId))
        {
            Refuse("insurer_context_unavailable");
            return;
        }

        InsurerContextAccessor accessor = services.GetRequiredService<InsurerContextAccessor>();
        if (await accessor.FindCurrentAsync(accountId, membershipId, http.RequestAborted)
            is not InsurerContext insurer)
        {
            Refuse("insurer_context_unavailable");
            return;
        }

        MembershipAuthority authority = await services.GetRequiredService<MembershipAuthorityReader>()
            .ReadAsync(membershipId, http.RequestAborted);
        if (!authority.AllowsAsInsurer(requirement.Operation))
        {
            Refuse("permission_denied");
            return;
        }

        bool hasMfa = user.FindFirstValue(SessionClaimTypes.AuthLevel) == AuthLevels.Mfa;
        if ((authority.RequiresMfa || requirement.RequireFreshMfa) && !hasMfa)
        {
            Refuse("mfa_required");
            return;
        }

        if (requirement.RequireFreshMfa
            && (services.GetService<IFreshMfaEvidence>() is not { } freshMfa
                || !await freshMfa.IsValidAsync(http, requirement.Operation.Code, http.RequestAborted)))
        {
            Refuse("fresh_authentication_required");
            return;
        }

        accessor.Establish(insurer);
        context.Succeed(requirement);

        void Refuse(string code) => context.Fail(new AuthorizationFailureReason(this, code));
    }
}
