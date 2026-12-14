using System.Security.Claims;
using Microsoft.AspNetCore.Http;

namespace InsuranceClaims.Modules.Iam.Contracts;

/// <summary>The account and verified brokerage destination of an authenticated personal request.</summary>
public sealed record PersonalSessionScope(Guid TenantId, Guid AccountId)
{
    public static PersonalSessionScope? From(HttpContext http) =>
        http.Request.IsHttps && http.User.Identity?.IsAuthenticated == true
        && http.User.FindFirstValue(SessionClaimTypes.AuthLevel) == AuthLevels.Otp
        && !http.User.HasClaim(claim => claim.Type == SessionClaimTypes.MembershipId)
        && http.Features.Get<TenantRequestContext>() is { } destination
        && Guid.TryParse(http.User.FindFirstValue(SessionClaimTypes.AccountId), out Guid accountId)
        && accountId != Guid.Empty ? new(destination.TenantId, accountId) : null;
}
