using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using InsuranceClaims.Modules.Iam.Contracts;
using Microsoft.AspNetCore.Http;

namespace InsuranceClaims.Modules.Iam.Authentication;

internal sealed class FreshActionMfa(StaffSignIn signIn) : IFreshMfaEvidence
{
    internal const string Purpose = "StaffFreshAction";
    internal const string Cookie = "__Host-ic_fresh_action";
    internal const string CodeHeader = "X-Fresh-MFA-Code";

    internal static string? ResourceParameter(string? operation) => operation switch
    {
        "Case.Representation.Review" or "Case.Representation.Revoke" => "requestId",
        "Case.Close" or "Case.Reopen" or "Case.PersonalGrant.Approve" or "Case.PersonalGrant.Revoke"
            or "ClaimFinance.ReportExternalPayment" => "caseId",
        "ClaimFinance.ApproveInitialAmount" => "referralId",
        "ClaimDisposition.Record" or "ClaimFinance.RecordVerifiedPayment" => "requestId",
        "Relationship.Approve" => "relationshipId",
        "InsurerMember.ChangeRoles" or "InsurerMember.Deactivate" or "Member.ResetPassword" => "membershipId",
        DelegationActions.Grant or DelegationActions.Revoke or DelegationActions.PlatformGrant
            or DelegationActions.PlatformRevoke => "delegationId",
        "PaymentDiscrepancy.ResolveWithoutAdjustment" => "discrepancyId",
        "ClaimFinance.CorrectExternalPayment" or "ClaimFinance.VoidExternalPayment" => "paymentId",
        PlatformOrganizationAccess.Create or PlatformOrganizationAccess.Update or PlatformOrganizationAccess.AssignInitialAdmin
            or PlatformOrganizationAccess.Suspend or PlatformOrganizationAccess.Reactivate
            or PlatformOrganizationAccess.RecordSubscription
            or PlatformOrganizationAccess.BrandPrefix + "SaveDraft" or PlatformOrganizationAccess.BrandPrefix + "Preview"
            or PlatformOrganizationAccess.BrandPrefix + "Publish" or PlatformOrganizationAccess.BrandPrefix + "Rollback"
            or PlatformOrganizationAccess.BrandPrefix + "Reset" => "organizationId",
        _ when PlatformFeatureActions.IsAction(operation) || PlatformOrganizationAccess.IsCatalogPublication(operation) => "organizationId",
        _ => null,
    };

    internal Task<SignInStart> StartAsync(ClaimsPrincipal caller, string operation, Guid resourceId, string version,
        string captchaResponse, CancellationToken cancellationToken, Guid? organizationScope = null)
    {
        return IdentityOf(caller, operation) is { } actor
            ? signIn.StartFreshCodeAsync(actor.AccountId, actor.MembershipId, captchaResponse,
                pending => Binding(pending, actor, operation, resourceId, version, organizationScope), cancellationToken, actor.Platform)
            : Task.FromResult(new SignInStart(SignInOutcome.InvalidCredentials));
    }

    public async Task<bool> IsValidAsync(HttpContext request, string operationCode, CancellationToken cancellationToken)
    {
        if (ResourceParameter(operationCode) is not { } resourceKey || IdentityOf(request.User, operationCode) is not { } actor
            || !Guid.TryParse(request.Request.RouteValues[resourceKey]?.ToString(), out Guid resourceId)
            || request.Request.Headers.IfMatch is not [{ } version] || !IsVersionTag(version, operationCode)
            || request.Request.Headers[CodeHeader] is not [{ } code] || !OtpCodes.IsWellFormed(code)
            || request.Request.Cookies[Cookie] is not { Length: 109 } token
            || PendingChallenge.Parse(token) is not { } pending || pending.MembershipId != actor.MembershipId)
        {
            return false;
        }

        Guid? organizationScope = null;
        if (DelegationActions.IsPlatform(operationCode))
        {
            if (!Guid.TryParse(request.Request.RouteValues["organizationId"]?.ToString(), out Guid organization) || organization == Guid.Empty)
            {
                return false;
            }
            organizationScope = organization;
        }

        return await signIn.VerifyFreshCodeAsync(actor.AccountId, pending.ChallengeId,
            Binding(pending, actor, operationCode, resourceId, version, organizationScope), code, cancellationToken);
    }

    internal static bool IsVersionTag(string? value, string? operation = null) =>
        (value is { Length: 13 } && value[0] == '"' && value[^1] == '"'
            && System.Buffers.Text.Base64Url.IsValid(value.AsSpan(1, value.Length - 2)))
        || (value == "\"0\"" && (operation is PlatformOrganizationAccess.Create or DelegationActions.Grant or DelegationActions.PlatformGrant
            or PlatformOrganizationAccess.RecordSubscription
            || operation == PlatformOrganizationAccess.BrandPrefix + "SaveDraft"
            || operation == PlatformOrganizationAccess.BrandPrefix + "Reset"
            || PlatformOrganizationAccess.IsCatalogPublication(operation)
            || PlatformFeatureActions.IsAction(operation)));

    internal static byte[] Binding(PendingChallenge pending, FreshActor actor, string operation, Guid resourceId, string version,
        Guid? organizationScope = null) =>
        SHA256.HashData([.. pending.Binding(), .. actor.AccountId.ToByteArray(), .. actor.MembershipId.ToByteArray(),
            .. actor.SessionId.ToByteArray(), .. resourceId.ToByteArray(), .. (organizationScope?.ToByteArray() ?? []),
            .. Encoding.UTF8.GetBytes(operation + ":" + version)]);

    private static FreshActor? IdentityOf(ClaimsPrincipal user, string operation)
    {
        bool platform = ResourceParameter(operation) == "organizationId" || DelegationActions.IsPlatform(operation);
        string authority = platform ? SessionClaimTypes.PlatformGrantId : SessionClaimTypes.MembershipId;
        return user.Identity?.IsAuthenticated == true && user.FindFirstValue(SessionClaimTypes.AuthLevel) == AuthLevels.Mfa
            && Guid.TryParse(user.FindFirstValue(SessionClaimTypes.AccountId), out Guid account)
            && Guid.TryParse(user.FindFirstValue(authority), out Guid grant)
            && Guid.TryParse(user.FindFirstValue(SessionClaimTypes.SessionId), out Guid session)
                ? new FreshActor(account, grant, session, platform) : null;
    }

    internal sealed record FreshActor(Guid AccountId, Guid MembershipId, Guid SessionId, bool Platform = false);
}
