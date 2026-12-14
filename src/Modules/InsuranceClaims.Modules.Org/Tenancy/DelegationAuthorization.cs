using System.Security.Claims;
using InsuranceClaims.Modules.Iam.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace InsuranceClaims.Modules.Org.Tenancy;

internal sealed record DelegationActor(Guid AccountId, Guid OrganizationId, Guid? MembershipId, Guid? TenantId,
    Guid? PlatformGrantId, bool Insurer);

internal sealed record DelegationOrganizationRequirement(bool Insurer) : IAuthorizationRequirement;

internal sealed class DelegationAuthorization(IServiceProvider services)
    : AuthorizationHandler<DelegationOrganizationRequirement>
{
    internal const string BrokeragePolicy = "brokerage-delegation";
    internal const string InsurerPolicy = "insurer-delegation";

    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context,
        DelegationOrganizationRequirement requirement)
    {
        if (context.Resource is not HttpContext http || context.User.Identity?.IsAuthenticated != true)
        {
            return;
        }

        if (context.User.FindFirstValue(SessionClaimTypes.AuthLevel) != AuthLevels.Mfa
            || !Guid.TryParse(context.User.FindFirstValue(SessionClaimTypes.AccountId), out Guid accountId)
            || !Guid.TryParse(context.User.FindFirstValue(SessionClaimTypes.MembershipId), out Guid membershipId))
        {
            context.Fail(new AuthorizationFailureReason(this, "delegation_context_unavailable"));
            return;
        }

        DelegationActor? actor = requirement.Insurer
            ? await InsurerAsync(http, accountId, membershipId)
            : await BrokerageAsync(http, accountId, membershipId);
        if (actor is null)
        {
            context.Fail(new AuthorizationFailureReason(this, "delegation_context_unavailable"));
            return;
        }

        http.Features.Set(actor);
        context.Succeed(requirement);
    }

    private async Task<DelegationActor?> InsurerAsync(HttpContext http, Guid accountId, Guid membershipId)
    {
        if (http.Features.Get<TenantRequestContext>() is not null)
        {
            return null;
        }

        var context = await services.GetRequiredService<InsurerContextAccessor>()
            .FindCurrentAsync(accountId, membershipId, http.RequestAborted);
        return context is null ? null : new(accountId, context.OrganizationId, membershipId, null, null, Insurer: true);
    }

    private async Task<DelegationActor?> BrokerageAsync(HttpContext http, Guid accountId, Guid membershipId)
    {
        TenantContextAccessor accessor = services.GetRequiredService<TenantContextAccessor>();
        if (!await accessor.EstablishAsync(accountId, membershipId, http.RequestAborted)
            || (http.Features.Get<TenantRequestContext>() is { } destination
                && accessor.Context!.OrganizationId != destination.OrganizationId))
        {
            return null;
        }

        var tenant = accessor.Context!;
        return new(accountId, tenant.OrganizationId, membershipId, tenant.TenantId, null, Insurer: false);
    }
}
