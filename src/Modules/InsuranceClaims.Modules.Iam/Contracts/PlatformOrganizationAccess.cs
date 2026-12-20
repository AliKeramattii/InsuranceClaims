using System.Security.Claims;
using Microsoft.AspNetCore.Http;

namespace InsuranceClaims.Modules.Iam.Contracts;

public static class PlatformOrganizationAccess
{
    public const string Policy = "platform-organization-administration";
    public const string Route = "/api/platform/organizations";
    public const string Create = "PlatformOrganization.Create";
    public const string Update = "PlatformOrganization.Update";
    public const string AssignInitialAdmin = "PlatformOrganization.AssignInitialAdmin";
    public const string Suspend = "PlatformOrganization.Suspend";
    public const string Reactivate = "PlatformOrganization.Reactivate";
    public const string RecordSubscription = "PlatformOrganization.RecordSubscription";
    public const string BrandPrefix = "PlatformOrganization.Brand.";
    public static bool IsCatalogPublication(string? operation) =>
        operation is "Catalog.Publish.AccidentKind" or "Catalog.Publish.LossKind";

    public static bool IsAllowed(ClaimsPrincipal user, HttpContext http) =>
        http.Features.Get<TenantRequestContext>() is null
        && user.Identity?.IsAuthenticated == true
        && user.FindFirstValue(SessionClaimTypes.AuthLevel) == AuthLevels.Mfa
        && !user.HasClaim(claim => claim.Type == SessionClaimTypes.MembershipId)
        && Guid.TryParse(user.FindFirstValue(SessionClaimTypes.PlatformGrantId), out Guid grant) && grant != Guid.Empty
        && Guid.TryParse(user.FindFirstValue(SessionClaimTypes.SessionId), out Guid session) && session != Guid.Empty
        && Guid.TryParse(user.FindFirstValue(SessionClaimTypes.AccountId), out Guid account) && account != Guid.Empty;
}
