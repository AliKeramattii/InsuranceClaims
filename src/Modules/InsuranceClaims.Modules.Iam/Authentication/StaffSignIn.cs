using System.Security.Cryptography;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Iam.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;

namespace InsuranceClaims.Modules.Iam.Authentication;

internal enum SignInOutcome
{
    CodeSent,
    PasswordChangeCodeSent,
    SignedIn,
    Unavailable,
    CaptchaRejected,
    InvalidCredentials,
    MembershipSelectionRequired,
    CodeRequestedTooSoon,
    TemporarilyLocked,

    /// <summary>Another code needs the password again, whatever the reason.</summary>
    PasswordRequired,
}

internal sealed record SignInStart(
    SignInOutcome Outcome,
    PendingChallenge? Challenge = null,
    IReadOnlyList<StaffMembership>? Memberships = null,
    VerifiedStaff? Staff = null,
    TimeSpan? RetryAfter = null,
    DateTimeOffset? ResendAt = null,
    string? MaskedPhone = null);

internal enum PasswordChange
{
    Changed,
    Rejected,
    SamePassword,
}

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
    PlatformGrants platformGrants,
    PhoneProtector phones)
{
    private const string Purpose = "StaffSignIn";
    private const string PlatformPurpose = "PlatformSignIn";
    private const string PasswordChangePurpose = "StaffPasswordChange";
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

        DateTimeOffset provedAt = clock.GetUtcNow();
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

        if (credential.TemporaryPasswordExpiresAt is DateTimeOffset temporaryUntil)
        {
            return await StartPasswordChangeAsync(credential, temporaryUntil, platform, destination, provedAt, cancellationToken);
        }

        if (platform)
        {
            Guid? grantId = await platformGrants.FindCurrentAsync(credential.AccountId, cancellationToken);
            PhoneCredential? platformPhone = grantId is null ? null
                : await VerifiedPhoneAsync(credential.AccountId, cancellationToken);
            return platformPhone is null
                ? await RefuseAsync("NoUsablePlatformAuthority", credential.AccountId, cancellationToken)
                : WithPhone(platformPhone, await challenges.IssueAsync(OtpTarget.Registered(platformPhone), PlatformPurpose,
                    grantId!.Value, cancellationToken, provedAt: provedAt));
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
            : WithPhone(phone, await challenges.IssueAsync(OtpTarget.Registered(phone), Purpose, chosen.MembershipId,
                cancellationToken, staffTenantId: destination?.TenantId, provedAt: provedAt));
    }

    /// <summary>
    /// Another code for the sign-in this browser has begun, without the password again (ADR-260). It is
    /// refused unless the code before it is still live and everything the password opened still holds. The
    /// caller learns only that the password is needed, never why.
    /// </summary>
    internal async Task<SignInStart> ResendAsync(
        PendingChallenge pending, TenantRequestContext? destination, CancellationToken cancellationToken)
    {
        if (!delivery.IsConfigured || !codes.IsConfigured)
        {
            return new(SignInOutcome.Unavailable);
        }

        AuthenticationChallenge? challenge = await database.AuthenticationChallenges.AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.ChallengeId == pending.ChallengeId
                    && (x.PurposeCode == Purpose || x.PurposeCode == PlatformPurpose || x.PurposeCode == PasswordChangePurpose),
                cancellationToken);
        if (challenge?.AccountId is not Guid accountId || pending.ProvedAt is not { } provedAt
            || !CryptographicOperations.FixedTimeEquals(challenge.ContextBinding, pending.Binding()))
        {
            return await RefuseResendAsync("ChallengeRejected", challenge?.AccountId);
        }

        if (await EligiblePhoneAsync(challenge, accountId, pending.MembershipId, provedAt, destination, cancellationToken)
            is not { } phone)
        {
            return await RefuseResendAsync("NoLongerEligible", accountId);
        }

        SignInStart start = await challenges.IssueAsync(
            OtpTarget.Registered(phone), challenge.PurposeCode, pending.MembershipId, cancellationToken,
            staffTenantId: challenge.StaffTenantId, provedAt: provedAt, replaces: pending);
        return start.Outcome switch
        {
            SignInOutcome.CodeSent when challenge.PurposeCode == PasswordChangePurpose =>
                WithPhone(phone, start) with { Outcome = SignInOutcome.PasswordChangeCodeSent },
            SignInOutcome.CodeSent => WithPhone(phone, start),
            SignInOutcome.Unavailable => start,
            _ => await RefuseResendAsync(start.Outcome.ToString(), accountId, start),
        };

        async Task<SignInStart> RefuseResendAsync(string reason, Guid? account, SignInStart? answer = null)
        {
            await audit.RecordRefusalAsync(new AuditRefusal("Session.ResendCode", reason, account), cancellationToken);
            return answer ?? new(SignInOutcome.PasswordRequired);
        }
    }

    /// <summary>The phone of the challenge, if the account could begin this same sign-in now.</summary>
    private async Task<PhoneCredential?> EligiblePhoneAsync(
        AuthenticationChallenge challenge, Guid accountId, Guid scopeId, DateTimeOffset provedAt,
        TenantRequestContext? destination, CancellationToken cancellationToken)
    {
        DateTimeOffset now = clock.GetUtcNow();
        bool passwordChange = challenge.PurposeCode == PasswordChangePurpose;
        if (!await IsAccountActiveAsync(accountId, cancellationToken)
            || !await database.StaffCredentials.AnyAsync(
                x => x.AccountId == accountId && x.RevokedAt == null && x.CredentialState == Active && x.ChangedAt <= provedAt
                    && (passwordChange
                        ? x.StaffCredentialId == scopeId && x.TemporaryPasswordExpiresAt > now
                        : x.TemporaryPasswordExpiresAt == null),
                cancellationToken))
        {
            return null;
        }

        bool allowed;
        if (challenge.PurposeCode == PlatformPurpose)
        {
            allowed = destination is null && await platformGrants.FindCurrentAsync(accountId, cancellationToken) == scopeId;
        }
        else
        {
            IReadOnlyList<StaffMembership> memberships =
                await directory.FindActiveAsync(accountId, cancellationToken, destination?.OrganizationId);
            allowed = passwordChange
                ? memberships.Count > 0
                : challenge.StaffTenantId == destination?.TenantId && memberships.Any(x => x.MembershipId == scopeId);
        }

        PhoneCredential? phone = !allowed ? null
            : passwordChange ? await CurrentPhoneAsync(accountId, cancellationToken)
            : await VerifiedPhoneAsync(accountId, cancellationToken);
        return phone?.PhoneCredentialId == challenge.PhoneCredentialId ? phone : null;
    }

    /// <summary>
    /// Adds the end of the number to an answer that follows a correct password, so that its owner can see
    /// which phone to look at. A number that cannot be read is left out; it stops nothing.
    /// </summary>
    private SignInStart WithPhone(PhoneCredential phone, SignInStart start)
    {
        if (start.Outcome != SignInOutcome.CodeSent || !phones.IsConfigured)
        {
            return start;
        }

        try
        {
            return start with { MaskedPhone = PhoneNumbers.Mask(phones.Unprotect(phone.PhoneCredentialId, phone.ProtectedPhone)) };
        }
        catch (CryptographicException)
        {
            return start;
        }
    }

    /// <summary>
    /// A temporary password proves only that an administrator gave it. The code goes to the phone of
    /// the account, also when that phone has not been proved yet: receiving the code is the proof.
    /// </summary>
    private async Task<SignInStart> StartPasswordChangeAsync(
        StaffCredential credential, DateTimeOffset temporaryUntil, bool platform, TenantRequestContext? destination,
        DateTimeOffset provedAt, CancellationToken cancellationToken)
    {
        if (platform || temporaryUntil <= clock.GetUtcNow())
        {
            return await RefuseAsync("TemporaryPasswordNotUsable", credential.AccountId, cancellationToken);
        }

        if ((await directory.FindActiveAsync(credential.AccountId, cancellationToken, destination?.OrganizationId)).Count == 0)
        {
            return await RefuseAsync("NoUsableMembership", credential.AccountId, cancellationToken);
        }

        PhoneCredential? phone = await CurrentPhoneAsync(credential.AccountId, cancellationToken);
        if (phone is null)
        {
            return await RefuseAsync("NoVerifiedPhone", credential.AccountId, cancellationToken);
        }

        SignInStart start = WithPhone(phone, await challenges.IssueAsync(
            OtpTarget.Registered(phone), PasswordChangePurpose, credential.StaffCredentialId, cancellationToken,
            provedAt: provedAt));
        return start.Outcome == SignInOutcome.CodeSent
            ? start with { Outcome = SignInOutcome.PasswordChangeCodeSent } : start;
    }

    /// <summary>
    /// Replaces a temporary password. No session is started: the person signs in with the new password,
    /// and the rules of an ordinary sign-in apply.
    /// </summary>
    internal async Task<PasswordChange> ChangeTemporaryPasswordAsync(
        PendingChallenge pending, string code, string newPassword, CancellationToken cancellationToken)
    {
        if (!codes.IsConfigured)
        {
            return PasswordChange.Rejected;
        }

        AuthenticationChallenge? challenge = await database.AuthenticationChallenges.AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.ChallengeId == pending.ChallengeId && x.PurposeCode == PasswordChangePurpose, cancellationToken);
        if (challenge?.OtpVerifier is not byte[] expected
            || challenge.AccountId is not Guid accountId
            || !CryptographicOperations.FixedTimeEquals(challenge.ContextBinding, pending.Binding())
            || !await challenges.ClaimAttemptAsync(challenge.ChallengeId, cancellationToken)
            || !CryptographicOperations.FixedTimeEquals(expected, codes.Verifier(challenge.ChallengeId, code)))
        {
            return await RejectAsync("CodeRejected", challenge?.AccountId);
        }

        DateTimeOffset now = clock.GetUtcNow();
        Guid credentialId = pending.MembershipId;
        StaffCredential? credential = await database.StaffCredentials.AsNoTracking().SingleOrDefaultAsync(
            x => x.StaffCredentialId == credentialId && x.AccountId == accountId && x.RevokedAt == null
                && x.CredentialState == Active && x.TemporaryPasswordExpiresAt > now,
            cancellationToken);
        PhoneCredential? phone = await CurrentPhoneAsync(accountId, cancellationToken);
        if (credential?.PasswordVerifier is not string verifier
            || phone is null || phone.PhoneCredentialId != challenge.PhoneCredentialId)
        {
            return await RejectAsync("NoLongerEligible", accountId);
        }

        if (passwords.Verify(verifier, newPassword) != PasswordVerificationResult.Failed)
        {
            return PasswordChange.SamePassword;
        }

        string replacement = passwords.Hash(newPassword);
        await using (IDbContextTransaction transaction = await database.Database.BeginTransactionAsync(cancellationToken))
        {
            // Each statement repeats its condition, so a reset or suspension made meanwhile wins.
            bool changed = await database.Accounts
                    .Where(x => x.AccountId == accountId && x.AccountStatus == Active)
                    .ExecuteUpdateAsync(
                        set => set.SetProperty(x => x.SecurityGeneration, x => x.SecurityGeneration + 1),
                        cancellationToken) == 1
                && await database.StaffCredentials
                    .Where(x => x.StaffCredentialId == credentialId && x.PasswordVerifier == verifier
                        && x.RevokedAt == null && x.CredentialState == Active && x.TemporaryPasswordExpiresAt > now)
                    .ExecuteUpdateAsync(
                        set => set
                            .SetProperty(x => x.PasswordVerifier, replacement)
                            .SetProperty(x => x.TemporaryPasswordExpiresAt, (DateTimeOffset?)null)
                            .SetProperty(x => x.ChangedAt, now),
                        cancellationToken) == 1
                && await challenges.ConsumeAsync(challenge.ChallengeId, cancellationToken)
                && await database.PhoneCredentials
                    .Where(x => x.PhoneCredentialId == phone.PhoneCredentialId && x.BindingState == "Current" && x.RevokedAt == null)
                    .ExecuteUpdateAsync(
                        set => set.SetProperty(x => x.VerifiedAt, x => x.VerifiedAt ?? now), cancellationToken) == 1;
            if (changed)
            {
                await audit.AppendAsync(
                    transaction.GetDbTransaction(),
                    new AuditEffect("Staff.ReplaceTemporaryPassword", accountId, null, null, "Account", accountId)
                    {
                        AuditKind = "SecurityEvent",
                        OutcomeCode = phone.VerifiedAt is null ? "PhoneVerified" : "Succeeded",
                    },
                    cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return PasswordChange.Changed;
            }
        }

        return await RejectAsync("NoLongerEligible", accountId);

        async Task<PasswordChange> RejectAsync(string reason, Guid? account)
        {
            await audit.RecordRefusalAsync(
                new AuditRefusal("Staff.ReplaceTemporaryPassword", reason, account), cancellationToken);
            return PasswordChange.Rejected;
        }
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

        DateTimeOffset provedAt = pending.ProvedAt ?? challenge.IssuedAt;
        // A password changed since it was proved voids the sign-in, also one that a second code prolonged.
        bool credentialActive = await database.StaffCredentials.AnyAsync(
            x => x.AccountId == accountId && x.RevokedAt == null && x.CredentialState == Active && x.ChangedAt <= provedAt,
            cancellationToken);
        if (challenge.PurposeCode == PlatformPurpose)
        {
            if (credentialActive && await IsAccountActiveAsync(accountId, cancellationToken)
                && await platformGrants.FindCurrentAsync(accountId, cancellationToken) == pending.MembershipId
                && (await VerifiedPhoneAsync(accountId, cancellationToken))?.PhoneCredentialId == challenge.PhoneCredentialId)
            {
                return new VerifiedStaff(accountId, null, provedAt, pending.MembershipId);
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
            // The time of the password, which a second code does not renew.
            return new VerifiedStaff(accountId, membership, provedAt);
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

    /// <summary>The proved phone of the account or, only if it has none, the one it was created with.</summary>
    private Task<PhoneCredential?> CurrentPhoneAsync(Guid accountId, CancellationToken cancellationToken) =>
        database.PhoneCredentials.AsNoTracking()
            .Where(x => x.AccountId == accountId && x.BindingState == "Current" && x.RevokedAt == null)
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
