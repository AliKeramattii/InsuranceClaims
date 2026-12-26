using System.Buffers.Binary;
using System.Buffers.Text;
using System.Globalization;
using System.Security.Cryptography;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Iam.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;

namespace InsuranceClaims.Modules.Iam.Authentication;

/// <summary>
/// What the browser that started a sign-in must present with the code. The random secret ties the
/// code to that browser; the stored binding also covers the chosen membership, so neither can be
/// swapped. A class, so that formatting it cannot print the secret.
/// </summary>
internal sealed class PendingChallenge
{
    private const int SecretBytes = 32;

    private readonly byte[] secret;

    private PendingChallenge(
        Guid challengeId, Guid membershipId, byte[] secret, DateTimeOffset expiresAt, DateTimeOffset? provedAt)
    {
        ProvedAt = provedAt;
        ChallengeId = challengeId;
        MembershipId = membershipId;
        this.secret = secret;
        ExpiresAt = expiresAt;
    }

    internal Guid ChallengeId { get; }

    internal Guid MembershipId { get; }

    /// <summary>Set when the challenge is created; not carried by the cookie.</summary>
    internal DateTimeOffset ExpiresAt { get; }

    /// <summary>
    /// When the password of a staff sign-in was checked. Another code keeps it, so asking for one does not
    /// make an old password look newly proved. The binding covers it: the browser carries it, but cannot change it.
    /// </summary>
    internal DateTimeOffset? ProvedAt { get; }

    internal byte[] Binding() => SHA256.HashData(
        [.. ChallengeId.ToByteArray(), .. MembershipId.ToByteArray(), .. secret, .. ProvedAtBytes()]);

    internal string Serialize()
    {
        string value = $"{ChallengeId:N}.{MembershipId:N}.{Base64Url.EncodeToString(secret)}";
        return ProvedAt is { } at ? value + "." + at.UtcTicks.ToString(CultureInfo.InvariantCulture) : value;
    }

    internal static PendingChallenge Create(Guid membershipId, DateTimeOffset expiresAt, DateTimeOffset? provedAt = null) =>
        new(Guid.NewGuid(), membershipId, RandomNumberGenerator.GetBytes(SecretBytes), expiresAt, provedAt);

    private byte[] ProvedAtBytes()
    {
        if (ProvedAt is not { } at)
        {
            return [];
        }

        byte[] ticks = new byte[sizeof(long)];
        BinaryPrimitives.WriteInt64BigEndian(ticks, at.UtcTicks);
        return ticks;
    }

    internal static PendingChallenge? Parse(string? value)
    {
        string[] parts = value?.Split('.') ?? [];
        DateTimeOffset? provedAt = null;
        if (parts.Length == 4)
        {
            if (!long.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out long ticks)
                || ticks > DateTimeOffset.MaxValue.UtcTicks)
            {
                return null;
            }

            provedAt = new DateTimeOffset(ticks, TimeSpan.Zero);
            parts = parts[..3];
        }

        if (parts is not [var challenge, var membership, var encoded]
            || !Guid.TryParseExact(challenge, "N", out Guid challengeId)
            || !Guid.TryParseExact(membership, "N", out Guid membershipId)
            || encoded.Length != Base64Url.GetEncodedLength(SecretBytes)
            || !Base64Url.IsValid(encoded))
        {
            return null;
        }

        return new PendingChallenge(challengeId, membershipId, Base64Url.DecodeFromChars(encoded), default, provedAt);
    }
}

internal sealed record OtpTarget(Guid? AccountId, Guid DeliveryId, byte[] ProtectedPhone, byte[]? PersonalPhoneKey,
    Guid? PersonalTenantId = null)
{
    internal static OtpTarget Registered(PhoneCredential phone) =>
        new(phone.AccountId, phone.PhoneCredentialId, phone.ProtectedPhone, null);
}

/// <summary>Issues and replaces OTP generations, counts attempts and allows exactly one consumption.</summary>
internal sealed partial class OtpChallenges(
    IamDbContext database, TimeProvider clock, OtpCodes codes, IOtpDelivery delivery, IAuditTrail audit,
    ILogger<OtpChallenges> logger)
{
    private const string Active = "Active";

    internal bool IsConfigured => delivery.IsConfigured && codes.IsConfigured;

    /// <param name="provedAt">When the password was checked, for a staff sign-in.</param>
    /// <param name="replaces">
    /// The challenge another code is asked for without the password. It must still be the live one.
    /// </param>
    internal async Task<SignInStart> IssueAsync(
        OtpTarget target, string purpose, Guid membershipId, CancellationToken cancellationToken,
        Func<PendingChallenge, byte[]>? bind = null, Guid? staffTenantId = null,
        DateTimeOffset? provedAt = null, PendingChallenge? replaces = null)
    {
        DateTimeOffset now = clock.GetUtcNow();
        PendingChallenge pending = PendingChallenge.Create(membershipId, now + AuthenticationPolicy.OtpLifetime, provedAt);
        string code = OtpCodes.NewCode();
        bool personal = target.PersonalPhoneKey is not null;
        IQueryable<AuthenticationChallenge> scope = database.AuthenticationChallenges.Where(x => x.PurposeCode == purpose);
        scope = personal
            ? scope.Where(x => x.PersonalTenantId == target.PersonalTenantId && x.PersonalPhoneKey == target.PersonalPhoneKey)
            : scope.Where(x => x.AccountId == target.AccountId);
        DateTimeOffset? resendAt;

        try
        {
            await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);

            // Closing first takes the row lock, so a code being tried right now is counted before it.
            IQueryable<AuthenticationChallenge> live = scope.Where(x => x.ChallengeState == Active);
            if (replaces is not null)
            {
                live = live.Where(x => x.ChallengeId == replaces.ChallengeId && x.ExpiresAt > now);
            }

            int closed = await live
                .ExecuteUpdateAsync(set => set.SetProperty(x => x.ChallengeState, "Revoked"), cancellationToken);
            if (replaces is not null && closed != 1)
            {
                // Used, replaced, expired, or voided by a password reset since it was read.
                return new(SignInOutcome.PasswordRequired);
            }

            List<AuthenticationChallenge> recent = await scope.AsNoTracking()
                .OrderByDescending(x => x.ChallengeGeneration)
                .Take(AuthenticationPolicy.MaxCodesPerWindow)
                .ToListAsync(cancellationToken);
            AuthenticationChallenge? previous = recent.FirstOrDefault();

            // Returning without committing leaves the earlier code as it was.
            if (previous?.CooldownUntil > now)
            {
                return new(SignInOutcome.TemporarilyLocked);
            }

            // The codes already sent decide when one more may follow. Every code counts, also a used one.
            DateTimeOffset? windowEnds = WindowEnds(recent.Select(x => x.IssuedAt));
            if (replaces is not null && (windowEnds > now || provedAt is not { } proved || now >= proved + AuthenticationPolicy.OtpWindow))
            {
                return new(SignInOutcome.PasswordRequired);
            }

            DateTimeOffset? wait = previous?.ResendEligibleAt > now && (personal || previous.ChallengeState != "Consumed")
                ? previous.ResendEligibleAt : null;
            if (personal && windowEnds > now)
            {
                wait = Later(wait, windowEnds);
            }

            if (wait is { } until)
            {
                return new(SignInOutcome.CodeRequestedTooSoon, RetryAfter: until - now);
            }

            resendAt = Later(now + AuthenticationPolicy.OtpResendInterval,
                WindowEnds(recent.Select(x => x.IssuedAt).Prepend(now)));
            if (!personal && (provedAt is not { } first || resendAt >= first + AuthenticationPolicy.OtpWindow
                || resendAt >= pending.ExpiresAt))
            {
                resendAt = null;
            }

            // A success or a cooldown that has run out ends the series of consecutive failures.
            bool startsAgain = previous is null
                || previous.ChallengeState == "Consumed"
                || previous.CooldownUntil is not null;

            database.AuthenticationChallenges.Add(new AuthenticationChallenge
            {
                ChallengeId = pending.ChallengeId,
                AccountId = target.AccountId,
                PhoneCredentialId = personal ? null : target.DeliveryId,
                PurposeCode = purpose,
                PersonalPhoneKey = target.PersonalPhoneKey,
                PersonalTenantId = target.PersonalTenantId,
                StaffTenantId = staffTenantId,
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
            if (personal)
            {
                await audit.AppendAsync(transaction.GetDbTransaction(),
                    new AuditEffect("PersonalOtp.Issue", null, target.PersonalTenantId, null, "AuthenticationChallenge", pending.ChallengeId)
                    {
                        AuditKind = "SecurityEvent",
                        ServiceActor = "AnonymousCaller",
                        OutcomeCode = startsAgain ? "Issued" : "Replaced",
                    }, cancellationToken);
            }
            else if (replaces is not null)
            {
                await audit.AppendAsync(transaction.GetDbTransaction(),
                    new AuditEffect("Session.ResendCode", target.AccountId, staffTenantId, null, "AuthenticationChallenge", pending.ChallengeId)
                    {
                        AuditKind = "SecurityEvent",
                        OutcomeCode = "Replaced",
                    }, cancellationToken);
            }
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException failure) when (failure.InnerException is SqlException { Number: 2601 or 2627 })
        {
            return new(SignInOutcome.CodeRequestedTooSoon, RetryAfter: AuthenticationPolicy.OtpResendInterval);
        }

        try
        {
            await delivery.DeliverAsync(
                new OtpDeliveryRequest(target.DeliveryId, target.ProtectedPhone, code, pending.ExpiresAt),
                cancellationToken);
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            // Only the type: a provider's message may repeat the number or the code.
            LogDeliveryFailed(logger, failure.GetType().Name);
            await database.AuthenticationChallenges
                .Where(x => x.ChallengeId == pending.ChallengeId && x.ChallengeState == Active)
                .ExecuteUpdateAsync(set => set.SetProperty(x => x.ChallengeState, "Revoked"), cancellationToken);
            if (personal)
            {
                await audit.RecordRefusalAsync(new AuditRefusal("PersonalOtp.Delivery", "DeliveryFailed", null),
                    cancellationToken);
            }
            return new(SignInOutcome.Unavailable);
        }

        return new(SignInOutcome.CodeSent, pending, ResendAt: resendAt);
    }

    /// <summary>When the oldest of the newest codes leaves the window, or null while the window is not full.</summary>
    private static DateTimeOffset? WindowEnds(IEnumerable<DateTimeOffset> newestFirst) =>
        newestFirst.Take(AuthenticationPolicy.MaxCodesPerWindow).ToArray() is { Length: AuthenticationPolicy.MaxCodesPerWindow } full
            ? full[^1] + AuthenticationPolicy.OtpWindow : null;

    private static DateTimeOffset? Later(DateTimeOffset? first, DateTimeOffset? second) =>
        first is null || second > first ? second : first;

    /// <summary>Counts the attempt in one atomic statement, only while the code can still be used.</summary>
    internal async Task<bool> ClaimAttemptAsync(Guid challengeId, CancellationToken cancellationToken)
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
    internal async Task<bool> ConsumeAsync(Guid challengeId, CancellationToken cancellationToken)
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

    [LoggerMessage(Level = LogLevel.Error, Message = "OTP delivery failed with {FailureType}.")]
    private static partial void LogDeliveryFailed(ILogger logger, string failureType);
}
