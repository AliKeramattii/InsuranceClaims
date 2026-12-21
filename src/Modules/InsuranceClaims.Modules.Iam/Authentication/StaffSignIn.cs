using System.Security.Cryptography;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Iam.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace InsuranceClaims.Modules.Iam.Authentication;

internal enum SignInOutcome
{
    CodeSent,
    SignedIn,
    Unavailable,
    CaptchaRejected,
    InvalidCredentials,
    MembershipSelectionRequired,
    CodeRequestedTooSoon,
    TemporarilyLocked,
}

internal sealed record SignInStart(
    SignInOutcome Outcome,
    PendingChallenge? Challenge = null,
    IReadOnlyList<StaffMembership>? Memberships = null,
    VerifiedStaff? Staff = null);

internal sealed record VerifiedStaff(Guid AccountId, StaffMembership? Membership, DateTimeOffset VerifiedAt,
    Guid? PlatformGrantId = null);

/// <summary>
/// Staff sign-in: CAPTCHA and password, then, for a membership in the MFA scope of ADR-087, a code
/// sent to the registered, verified phone. ORG decides the scope; a session made without the code is
/// marked so, and is refused as soon as the membership gains a right that requires it. Failures look
/// alike to the caller, and nothing the caller typed is ever logged. Every refused password or code
/// leaves one audit record, which names the account when it is known and never anything typed.
/// </summary>
internal sealed partial class StaffSignIn(
    IamDbContext database,
    TimeProvider clock,
    Passwords passwords,
    OtpCodes codes,
    OtpChallenges challenges,
    ICaptchaVerifier captcha,
    IOtpDelivery delivery,
    IStaffMembershipDirectory directory,
    IAuditTrail audit,
    ILogger<StaffSignIn> logger,
    PlatformGrants platformGrants)
{
    private const string Purpose = "StaffSignIn";
    private const string PlatformPurpose = "PlatformSignIn";
    private const string Active = "Active";

    internal static string NormalizeLogin(string loginIdentifier) => loginIdentifier.Trim().ToLowerInvariant();

    internal async Task<SignInStart> StartAsync(
        string loginIdentifier,
        string password,
        string captchaResponse,
        Guid? membershipId,
        TenantRequestContext? destination,
        CancellationToken cancellationToken, bool platform = false)
    {
        if (!captcha.IsConfigured || !delivery.IsConfigured || !codes.IsConfigured)
        {
            LogUnavailable(logger, captcha.IsConfigured, delivery.IsConfigured, codes.IsConfigured);
            return new(SignInOutcome.Unavailable);
        }

        if (!await captcha.VerifyAsync(captchaResponse, "signin", cancellationToken))
        {
            return new(SignInOutcome.CaptchaRejected);
        }

        string key = NormalizeLogin(loginIdentifier);
        StaffCredential? credential = await database.StaffCredentials.AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.LoginIdentifierKey == key && x.RevokedAt == null && x.CredentialState == Active,
                cancellationToken);

        // The attempt is counted before the password is checked, so that parallel guesses cannot
        // all be tried before any of them is counted.
        if (credential?.PasswordVerifier is not string verifier
            || !await ClaimPasswordAttemptAsync(credential.StaffCredentialId, cancellationToken))
        {
            passwords.SpendVerificationTime(password);
            return await RefuseAsync(
                credential is null ? "UnknownCredential" : "CredentialLocked", credential?.AccountId,
                cancellationToken);
        }

        PasswordVerificationResult result = passwords.Verify(verifier, password);
        if (result == PasswordVerificationResult.Failed)
        {
            return await RefuseAsync("WrongPassword", credential.AccountId, cancellationToken);
        }

        string current = result == PasswordVerificationResult.SuccessRehashNeeded
            ? passwords.Hash(password)
            : verifier;
        await database.StaffCredentials
            .Where(x => x.StaffCredentialId == credential.StaffCredentialId && x.PasswordVerifier == verifier)
            .ExecuteUpdateAsync(
                set => set
                    .SetProperty(x => x.FailedSignInCount, 0)
                    .SetProperty(x => x.LockedUntil, (DateTimeOffset?)null)
                    .SetProperty(x => x.PasswordVerifier, current),
                cancellationToken);

        if (!await IsAccountActiveAsync(credential.AccountId, cancellationToken))
        {
            return await RefuseAsync("AccountNotActive", credential.AccountId, cancellationToken);
        }

        if (platform)
        {
            Guid? grantId = await platformGrants.FindCurrentAsync(credential.AccountId, cancellationToken);
            PhoneCredential? platformPhone = grantId is null ? null
                : await VerifiedPhoneAsync(credential.AccountId, cancellationToken);
            return platformPhone is null
                ? await RefuseAsync("NoUsablePlatformAuthority", credential.AccountId, cancellationToken)
                : await challenges.IssueAsync(OtpTarget.Registered(platformPhone), PlatformPurpose,
                    grantId!.Value, cancellationToken);
        }

        DateTimeOffset membershipCheckedAt = clock.GetUtcNow();
        IReadOnlyList<StaffMembership> memberships =
            await directory.FindActiveAsync(credential.AccountId, cancellationToken, destination?.OrganizationId);
        if (membershipId is null && memberships.Count > 1)
        {
            return new(SignInOutcome.MembershipSelectionRequired, Memberships: memberships);
        }

        StaffMembership? chosen = membershipId is null
            ? memberships.SingleOrDefault()
            : memberships.SingleOrDefault(x => x.MembershipId == membershipId);

        if (chosen is null)
        {
            return await RefuseAsync("NoUsableMembership", credential.AccountId, cancellationToken);
        }

        if (!await directory.RequiresMfaAsync(chosen.MembershipId, cancellationToken))
        {
            return new(SignInOutcome.SignedIn, Staff: new VerifiedStaff(credential.AccountId, chosen, membershipCheckedAt));
        }

        PhoneCredential? phone = await VerifiedPhoneAsync(credential.AccountId, cancellationToken);
        return phone is null
            ? await RefuseAsync("NoVerifiedPhone", credential.AccountId, cancellationToken)
            : await challenges.IssueAsync(OtpTarget.Registered(phone), Purpose, chosen.MembershipId, cancellationToken,
                staffTenantId: destination?.TenantId);
    }

    private async Task<SignInStart> RefuseAsync(string reason, Guid? accountId, CancellationToken cancellationToken)
    {
        await audit.RecordRefusalAsync(new AuditRefusal("Session.SignIn", reason, accountId), cancellationToken);
        return new(SignInOutcome.InvalidCredentials);
    }

    /// <summary>
    /// Returns who signed in, or null for any reason at all: wrong, expired, already used, replaced,
    /// locked, another browser, or an account or membership that is no longer valid.
    /// </summary>
    internal async Task<VerifiedStaff?> CompleteAsync(
        PendingChallenge pending, string code, TenantRequestContext? destination, CancellationToken cancellationToken)
    {
        if (!codes.IsConfigured)
        {
            return null;
        }

        Guid? tenantId = destination?.TenantId;
        bool allowPlatform = destination is null;
        AuthenticationChallenge? challenge = await database.AuthenticationChallenges.AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.ChallengeId == pending.ChallengeId && x.StaffTenantId == tenantId
                    && (x.PurposeCode == Purpose || (allowPlatform && x.PurposeCode == PlatformPurpose)),
                cancellationToken);
        if (challenge?.OtpVerifier is not byte[] expected
            || challenge.AccountId is not Guid accountId
            || !CryptographicOperations.FixedTimeEquals(challenge.ContextBinding, pending.Binding())
            || !await challenges.ClaimAttemptAsync(challenge.ChallengeId, cancellationToken)
            || !CryptographicOperations.FixedTimeEquals(expected, codes.Verifier(challenge.ChallengeId, code))
            || !await challenges.ConsumeAsync(challenge.ChallengeId, cancellationToken))
        {
            await audit.RecordRefusalAsync(
                new AuditRefusal("Session.SignInCode", "CodeRejected", challenge?.AccountId), cancellationToken);
            return null;
        }

        bool credentialActive = await database.StaffCredentials.AnyAsync(
            x => x.AccountId == accountId && x.RevokedAt == null && x.CredentialState == Active,
            cancellationToken);
        if (challenge.PurposeCode == PlatformPurpose)
        {
            if (credentialActive && await IsAccountActiveAsync(accountId, cancellationToken)
                && await platformGrants.FindCurrentAsync(accountId, cancellationToken) == pending.MembershipId
                && (await VerifiedPhoneAsync(accountId, cancellationToken))?.PhoneCredentialId == challenge.PhoneCredentialId)
            {
                return new VerifiedStaff(accountId, null, challenge.IssuedAt, pending.MembershipId);
            }

            await audit.RecordRefusalAsync(
                new AuditRefusal("Session.SignInCode", "NoLongerEligible", accountId), cancellationToken);
            return null;
        }

        StaffMembership? membership = (await directory.FindActiveAsync(accountId, cancellationToken, destination?.OrganizationId))
            .SingleOrDefault(x => x.MembershipId == pending.MembershipId);

        if (credentialActive && membership is not null
            && await IsAccountActiveAsync(accountId, cancellationToken))
        {
            return new VerifiedStaff(accountId, membership, challenge.IssuedAt);
        }

        await audit.RecordRefusalAsync(
            new AuditRefusal("Session.SignInCode", "NoLongerEligible", accountId), cancellationToken);
        return null;
    }

    private Task<bool> IsAccountActiveAsync(Guid accountId, CancellationToken cancellationToken) =>
        database.Accounts.AnyAsync(x => x.AccountId == accountId && x.AccountStatus == Active, cancellationToken);

    private Task<PhoneCredential?> VerifiedPhoneAsync(Guid accountId, CancellationToken cancellationToken) =>
        database.PhoneCredentials.AsNoTracking()
            .Where(x => x.AccountId == accountId && x.BindingState == "Current"
                && x.VerifiedAt != null && x.RevokedAt == null)
            .OrderByDescending(x => x.VerifiedAt)
            .FirstOrDefaultAsync(cancellationToken);

    /// <summary>
    /// One atomic statement. False while locked. The fifth attempt in a row sets the lock, which a
    /// correct password then clears; after a lock has run out the count starts again.
    /// </summary>
    private async Task<bool> ClaimPasswordAttemptAsync(Guid credentialId, CancellationToken cancellationToken)
    {
        DateTimeOffset now = clock.GetUtcNow();
        DateTimeOffset? until = now + AuthenticationPolicy.Lockout;

        return await database.StaffCredentials
            .Where(x => x.StaffCredentialId == credentialId && (x.LockedUntil == null || x.LockedUntil <= now))
            .ExecuteUpdateAsync(
                set => set
                    .SetProperty(x => x.FailedSignInCount,
                        x => x.LockedUntil != null ? 1 : x.FailedSignInCount + 1)
                    .SetProperty(x => x.LockedUntil,
                        x => x.LockedUntil == null
                            && x.FailedSignInCount + 1 >= AuthenticationPolicy.MaxConsecutiveFailures
                                ? until
                                : null),
                cancellationToken) == 1;
    }

    /// <summary>
    /// Replaces any earlier code. The count of wrong codes carries over to the new one, so asking for
    /// another code does not buy more guesses. The database allows only one active challenge per
    /// account, which settles two requests arriving together.
    /// </summary>
    internal async Task<SignInStart> StartFreshCodeAsync(Guid accountId, Guid membershipId, string captchaResponse,
        Func<PendingChallenge, byte[]> bind, CancellationToken cancellationToken, bool platform = false)
    {
        if (!captcha.IsConfigured || !delivery.IsConfigured || !codes.IsConfigured)
        {
            return new(SignInOutcome.Unavailable);
        }
        if (!await captcha.VerifyAsync(captchaResponse, "fresh", cancellationToken))
        {
            return new(SignInOutcome.CaptchaRejected);
        }
        bool eligible = platform
            ? await platformGrants.FindCurrentAsync(accountId, cancellationToken) == membershipId
            : (await directory.FindActiveAsync(accountId, cancellationToken)).Any(x => x.MembershipId == membershipId);
        if (!eligible)
        {
            return new(SignInOutcome.InvalidCredentials);
        }
        PhoneCredential? phone = await VerifiedPhoneAsync(accountId, cancellationToken);
        return phone is null ? new(SignInOutcome.InvalidCredentials)
            : await challenges.IssueAsync(OtpTarget.Registered(phone), FreshActionMfa.Purpose, membershipId, cancellationToken, bind);
    }

    internal async Task<bool> VerifyFreshCodeAsync(Guid accountId, Guid challengeId, byte[] binding, string code,
        CancellationToken cancellationToken)
    {
        if (!codes.IsConfigured || !OtpCodes.IsWellFormed(code))
        {
            return false;
        }
        AuthenticationChallenge? challenge = await database.AuthenticationChallenges.AsNoTracking().SingleOrDefaultAsync(
            x => x.ChallengeId == challengeId && x.AccountId == accountId && x.PurposeCode == FreshActionMfa.Purpose,
            cancellationToken);
        if (challenge?.OtpVerifier is byte[] expected
            && CryptographicOperations.FixedTimeEquals(challenge.ContextBinding, binding)
            && await database.PhoneCredentials.AnyAsync(x => x.PhoneCredentialId == challenge.PhoneCredentialId
                && x.AccountId == accountId && x.BindingState == "Current" && x.VerifiedAt != null && x.RevokedAt == null,
                cancellationToken)
            && await challenges.ClaimAttemptAsync(challengeId, cancellationToken)
            && CryptographicOperations.FixedTimeEquals(expected, codes.Verifier(challengeId, code))
            && await challenges.ConsumeAsync(challengeId, cancellationToken))
        {
            return true;
        }

        await audit.RecordRefusalAsync(new AuditRefusal("Session.FreshAction", "CodeRejected", accountId), cancellationToken);
        return false;
    }

    [LoggerMessage(Level = LogLevel.Error,
        Message = "Staff sign-in is unavailable. CAPTCHA provider configured: {Captcha}; OTP delivery provider configured: {Delivery}; OTP key configured: {Key}.")]
    private static partial void LogUnavailable(ILogger logger, bool captcha, bool delivery, bool key);
}
