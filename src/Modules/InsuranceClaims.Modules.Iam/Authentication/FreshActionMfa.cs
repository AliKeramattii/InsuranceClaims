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
        "Case.Close" or "Case.Reopen" or "Case.PersonalGrant.Approve" or "Case.PersonalGrant.Revoke"
            or "ClaimFinance.ReportExternalPayment" => "caseId",
        "ClaimFinance.ApproveInitialAmount" => "referralId",
        "ClaimDisposition.Record" or "ClaimFinance.RecordVerifiedPayment" => "requestId",
        "Relationship.Approve" => "relationshipId",
        "PaymentDiscrepancy.ResolveWithoutAdjustment" => "discrepancyId",
        "ClaimFinance.CorrectExternalPayment" or "ClaimFinance.VoidExternalPayment" => "paymentId",
        PlatformOrganizationAccess.Create or PlatformOrganizationAccess.Update or PlatformOrganizationAccess.AssignInitialAdmin
            or PlatformOrganizationAccess.BrandPrefix + "SaveDraft" or PlatformOrganizationAccess.BrandPrefix + "Preview"
            or PlatformOrganizationAccess.BrandPrefix + "Publish" or PlatformOrganizationAccess.BrandPrefix + "Rollback"
            or PlatformOrganizationAccess.BrandPrefix + "Reset" => "organizationId",
        _ => null,
    };

    internal Task<SignInStart> StartAsync(ClaimsPrincipal caller, string operation, Guid resourceId, string version,
        string captchaResponse, CancellationToken cancellationToken)
    {
        return IdentityOf(caller, operation) is { } actor
            ? signIn.StartFreshCodeAsync(actor.AccountId, actor.MembershipId, captchaResponse,
                pending => Binding(pending, actor, operation, resourceId, version), cancellationToken, actor.Platform)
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

        return await signIn.VerifyFreshCodeAsync(actor.AccountId, pending.ChallengeId,
            Binding(pending, actor, operationCode, resourceId, version), code, cancellationToken);
    }

    internal static bool IsVersionTag(string? value, string? operation = null) =>
        (value is { Length: 13 } && value[0] == '"' && value[^1] == '"'
            && System.Buffers.Text.Base64Url.IsValid(value.AsSpan(1, value.Length - 2)))
        || (value == "\"0\"" && (operation == PlatformOrganizationAccess.Create
            || operation == PlatformOrganizationAccess.BrandPrefix + "SaveDraft"
            || operation == PlatformOrganizationAccess.BrandPrefix + "Reset"));

    internal static byte[] Binding(PendingChallenge pending, FreshActor actor, string operation, Guid resourceId, string version) =>
        SHA256.HashData([.. pending.Binding(), .. actor.AccountId.ToByteArray(), .. actor.MembershipId.ToByteArray(),
            .. actor.SessionId.ToByteArray(), .. resourceId.ToByteArray(), .. Encoding.UTF8.GetBytes(operation + ":" + version)]);

    private static FreshActor? IdentityOf(ClaimsPrincipal user, string operation)
    {
        bool platform = ResourceParameter(operation) == "organizationId";
        string authority = platform ? SessionClaimTypes.PlatformGrantId : SessionClaimTypes.MembershipId;
        return user.Identity?.IsAuthenticated == true && user.FindFirstValue(SessionClaimTypes.AuthLevel) == AuthLevels.Mfa
            && Guid.TryParse(user.FindFirstValue(SessionClaimTypes.AccountId), out Guid account)
            && Guid.TryParse(user.FindFirstValue(authority), out Guid grant)
            && Guid.TryParse(user.FindFirstValue(SessionClaimTypes.SessionId), out Guid session)
                ? new FreshActor(account, grant, session, platform) : null;
    }

    internal sealed record FreshActor(Guid AccountId, Guid MembershipId, Guid SessionId, bool Platform = false);
}
