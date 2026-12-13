using System.Buffers.Text;
using System.Security.Cryptography;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Iam.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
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

/// <summary>
/// What the browser that started a sign-in must present with the code. The random secret ties the
/// code to that browser; the stored binding also covers the chosen membership, so neither can be
/// swapped. A class, so that formatting it cannot print the secret.
/// </summary>
internal sealed class PendingChallenge
{
    private const int SecretBytes = 32;

    private readonly byte[] secret;

    private PendingChallenge(Guid challengeId, Guid membershipId, byte[] secret, DateTimeOffset expiresAt)
    {
        ChallengeId = challengeId;
        MembershipId = membershipId;
        this.secret = secret;
        ExpiresAt = expiresAt;
    }

    internal Guid ChallengeId { get; }

    internal Guid MembershipId { get; }

    /// <summary>Set when the challenge is created; not carried by the cookie.</summary>
    internal DateTimeOffset ExpiresAt { get; }

    internal byte[] Binding() => SHA256.HashData(
        [.. ChallengeId.ToByteArray(), .. MembershipId.ToByteArray(), .. secret]);

    internal string Serialize() => $"{ChallengeId:N}.{MembershipId:N}.{Base64Url.EncodeToString(secret)}";

    internal static PendingChallenge Create(Guid membershipId, DateTimeOffset expiresAt) =>
        new(Guid.NewGuid(), membershipId, RandomNumberGenerator.GetBytes(SecretBytes), expiresAt);

    internal static PendingChallenge? Parse(string? value)
    {
        if (value?.Split('.') is not [var challenge, var membership, var encoded]
            || !Guid.TryParseExact(challenge, "N", out Guid challengeId)
            || !Guid.TryParseExact(membership, "N", out Guid membershipId)
            || encoded.Length != Base64Url.GetEncodedLength(SecretBytes)
            || !Base64Url.IsValid(encoded))
        {
            return null;
        }

        return new PendingChallenge(challengeId, membershipId, Base64Url.DecodeFromChars(encoded), default);
    }
}

internal sealed record VerifiedStaff(Guid AccountId, StaffMembership Membership);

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
    ICaptchaVerifier captcha,
    IOtpDelivery delivery,
    IStaffMembershipDirectory directory,
    IAuditTrail audit,
    ILogger<StaffSignIn> logger)
{
    private const string Purpose = "StaffSignIn";
    private const string Active = "Active";

    internal static string NormalizeLogin(string loginIdentifier) => loginIdentifier.Trim().ToLowerInvariant();

    internal async Task<SignInStart> StartAsync(
        string loginIdentifier,
        string password,
        string captchaResponse,
        Guid? membershipId,
        CancellationToken cancellationToken)
    {
        if (!captcha.IsConfigured || !delivery.IsConfigured || !codes.IsConfigured)
        {
            LogUnavailable(logger, captcha.IsConfigured, delivery.IsConfigured, codes.IsConfigured);
            return new(SignInOutcome.Unavailable);
        }

        if (!await captcha.VerifyAsync(captchaResponse, cancellationToken))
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

        IReadOnlyList<StaffMembership> memberships =
            await directory.FindActiveAsync(credential.AccountId, cancellationToken);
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
            return new(SignInOutcome.SignedIn, Staff: new VerifiedStaff(credential.AccountId, chosen));
        }

        PhoneCredential? phone = await VerifiedPhoneAsync(credential.AccountId, cancellationToken);
        return phone is null
            ? await RefuseAsync("NoVerifiedPhone", credential.AccountId, cancellationToken)
            : await IssueCodeAsync(credential.AccountId, phone, chosen.MembershipId, cancellationToken);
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
        PendingChallenge pending, string code, CancellationToken cancellationToken)
    {
        if (!codes.IsConfigured)
        {
            return null;
        }

        AuthenticationChallenge? challenge = await database.AuthenticationChallenges.AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.ChallengeId == pending.ChallengeId && x.PurposeCode == Purpose, cancellationToken);
        if (challenge?.OtpVerifier is not byte[] expected
            || challenge.AccountId is not Guid accountId
            || !CryptographicOperations.FixedTimeEquals(challenge.ContextBinding, pending.Binding())
            || !await ClaimCodeAttemptAsync(challenge.ChallengeId, cancellationToken)
            || !CryptographicOperations.FixedTimeEquals(expected, codes.Verifier(challenge.ChallengeId, code))
            || !await ConsumeAsync(challenge.ChallengeId, cancellationToken))
        {
            await audit.RecordRefusalAsync(
                new AuditRefusal("Session.SignInCode", "CodeRejected", challenge?.AccountId), cancellationToken);
            return null;
        }

        bool credentialActive = await database.StaffCredentials.AnyAsync(
            x => x.AccountId == accountId && x.RevokedAt == null && x.CredentialState == Active,
            cancellationToken);
        StaffMembership? membership = (await directory.FindActiveAsync(accountId, cancellationToken))
            .SingleOrDefault(x => x.MembershipId == pending.MembershipId);

        if (credentialActive && membership is not null
            && await IsAccountActiveAsync(accountId, cancellationToken))
        {
            return new VerifiedStaff(accountId, membership);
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
        Func<PendingChallenge, byte[]> bind, CancellationToken cancellationToken)
    {
        if (!captcha.IsConfigured || !delivery.IsConfigured || !codes.IsConfigured)
        {
            return new(SignInOutcome.Unavailable);
        }
        if (!await captcha.VerifyAsync(captchaResponse, cancellationToken))
        {
            return new(SignInOutcome.CaptchaRejected);
        }
        if (!(await directory.FindActiveAsync(accountId, cancellationToken)).Any(x => x.MembershipId == membershipId))
        {
            return new(SignInOutcome.InvalidCredentials);
        }
        PhoneCredential? phone = await VerifiedPhoneAsync(accountId, cancellationToken);
        return phone is null ? new(SignInOutcome.InvalidCredentials)
            : await IssueCodeAsync(accountId, phone, membershipId, cancellationToken, FreshActionMfa.Purpose, bind);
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
            && await ClaimCodeAttemptAsync(challengeId, cancellationToken)
            && CryptographicOperations.FixedTimeEquals(expected, codes.Verifier(challengeId, code))
            && await ConsumeAsync(challengeId, cancellationToken))
        {
            return true;
        }

        await audit.RecordRefusalAsync(new AuditRefusal("Session.FreshAction", "CodeRejected", accountId), cancellationToken);
        return false;
    }

    private async Task<SignInStart> IssueCodeAsync(
        Guid accountId, PhoneCredential phone, Guid membershipId, CancellationToken cancellationToken,
        string purpose = Purpose, Func<PendingChallenge, byte[]>? bind = null)
    {
        DateTimeOffset now = clock.GetUtcNow();
        PendingChallenge pending = PendingChallenge.Create(membershipId, now + AuthenticationPolicy.OtpLifetime);
        string code = OtpCodes.NewCode();

        try
        {
            await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);

            // Closing first takes the row lock, so a code being tried right now is counted before it.
            await database.AuthenticationChallenges
                .Where(x => x.AccountId == accountId && x.PurposeCode == purpose && x.ChallengeState == Active)
                .ExecuteUpdateAsync(set => set.SetProperty(x => x.ChallengeState, "Revoked"), cancellationToken);

            AuthenticationChallenge? previous = await database.AuthenticationChallenges.AsNoTracking()
                .Where(x => x.AccountId == accountId && x.PurposeCode == purpose)
                .OrderByDescending(x => x.ChallengeGeneration)
                .FirstOrDefaultAsync(cancellationToken);

            // Returning without committing leaves the earlier code as it was.
            if (previous?.CooldownUntil > now)
            {
                return new(SignInOutcome.TemporarilyLocked);
            }

            if (previous is not null && previous.ChallengeState != "Consumed" && previous.ResendEligibleAt > now)
            {
                return new(SignInOutcome.CodeRequestedTooSoon);
            }

            // A success or a cooldown that has run out ends the series of consecutive failures.
            bool startsAgain = previous is null
                || previous.ChallengeState == "Consumed"
                || previous.CooldownUntil is not null;

            database.AuthenticationChallenges.Add(new AuthenticationChallenge
            {
                ChallengeId = pending.ChallengeId,
                AccountId = accountId,
                PhoneCredentialId = phone.PhoneCredentialId,
                PurposeCode = purpose,
                ContextBinding = bind?.Invoke(pending) ?? pending.Binding(),
                ChallengeGeneration = (previous?.ChallengeGeneration ?? 0) + 1,
                OtpVerifier = codes.Verifier(pending.ChallengeId, code),
                IssuedAt = now,
                ExpiresAt = pending.ExpiresAt,
                ResendEligibleAt = now + AuthenticationPolicy.OtpResendInterval,
                FailedAttemptCount = startsAgain ? 0 : previous!.FailedAttemptCount,
                ChallengeState = Active,
            });
            await database.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException failure) when (failure.InnerException is SqlException { Number: 2601 or 2627 })
        {
            return new(SignInOutcome.CodeRequestedTooSoon);
        }

        try
        {
            await delivery.DeliverAsync(
                new OtpDeliveryRequest(phone.PhoneCredentialId, phone.ProtectedPhone, code, pending.ExpiresAt),
                cancellationToken);
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            // Only the type: a provider's message may repeat the number or the code.
            LogDeliveryFailed(logger, failure.GetType().Name);
            await database.AuthenticationChallenges
                .Where(x => x.ChallengeId == pending.ChallengeId && x.ChallengeState == Active)
                .ExecuteUpdateAsync(set => set.SetProperty(x => x.ChallengeState, "Revoked"), cancellationToken);
            return new(SignInOutcome.Unavailable);
        }

        return new(SignInOutcome.CodeSent, pending);
    }

    /// <summary>Counts the attempt in one atomic statement, only while the code can still be used.</summary>
    private async Task<bool> ClaimCodeAttemptAsync(Guid challengeId, CancellationToken cancellationToken)
    {
        DateTimeOffset now = clock.GetUtcNow();
        DateTimeOffset? until = now + AuthenticationPolicy.Lockout;

        return await database.AuthenticationChallenges
            .Where(x => x.ChallengeId == challengeId
                && x.ChallengeState == Active
                && x.ExpiresAt > now
                && x.FailedAttemptCount < AuthenticationPolicy.MaxConsecutiveFailures
                && (x.CooldownUntil == null || x.CooldownUntil <= now))
            .ExecuteUpdateAsync(
                set => set
                    .SetProperty(x => x.FailedAttemptCount, x => x.FailedAttemptCount + 1)
                    .SetProperty(x => x.CooldownUntil,
                        x => x.FailedAttemptCount + 1 >= AuthenticationPolicy.MaxConsecutiveFailures
                            ? until
                            : null),
                cancellationToken) == 1;
    }

    /// <summary>Succeeds for exactly one caller, so a code signs in once.</summary>
    private async Task<bool> ConsumeAsync(Guid challengeId, CancellationToken cancellationToken)
    {
        DateTimeOffset? now = clock.GetUtcNow();

        return await database.AuthenticationChallenges
            .Where(x => x.ChallengeId == challengeId && x.ChallengeState == Active && x.ExpiresAt > now)
            .ExecuteUpdateAsync(
                set => set
                    .SetProperty(x => x.ChallengeState, "Consumed")
                    .SetProperty(x => x.ConsumedAt, now)
                    .SetProperty(x => x.FailedAttemptCount, 0)
                    .SetProperty(x => x.CooldownUntil, (DateTimeOffset?)null),
                cancellationToken) == 1;
    }

    [LoggerMessage(Level = LogLevel.Error,
        Message = "Staff sign-in is unavailable. CAPTCHA provider configured: {Captcha}; OTP delivery provider configured: {Delivery}; OTP key configured: {Key}.")]
    private static partial void LogUnavailable(ILogger logger, bool captcha, bool delivery, bool key);

    [LoggerMessage(Level = LogLevel.Error, Message = "OTP delivery failed with {FailureType}.")]
    private static partial void LogDeliveryFailed(ILogger logger, string failureType);
}
