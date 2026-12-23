using System.Data;
using System.Data.Common;
using System.Security.Cryptography;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Iam.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace InsuranceClaims.Modules.Iam.Authentication;

internal sealed class PersonalSignIn(
    IamDbContext database, TimeProvider clock, PhoneProtector phones, OtpCodes codes, OtpChallenges challenges,
    SessionService sessions, IAuditTrail audit)
{
    private const string Purpose = "PersonalSignIn";
    private const string Active = "Active";
    internal const int MaxMobileLength = 64;

    internal bool IsConfigured => phones.IsConfigured && challenges.IsConfigured;

    internal static string? NormalizeMobile(string? mobile) =>
        mobile is { Length: > 0 and <= MaxMobileLength } ? PhoneNumbers.Normalize(mobile) : null;

    internal async Task<SignInStart> StartAsync(TenantRequestContext tenant, string mobile, CancellationToken cancellationToken)
    {
        // The request and SMS flow are identical for every number; account resolution follows proof.
        Guid deliveryId = Guid.NewGuid();
        SignInStart result = await challenges.IssueAsync(
            new OtpTarget(null, deliveryId, phones.Protect(deliveryId, mobile), phones.LookupKey(mobile), tenant.TenantId),
            Purpose, Guid.Empty, cancellationToken);
        if (result.Outcome is SignInOutcome.CodeRequestedTooSoon or SignInOutcome.TemporarilyLocked)
        {
            await RejectAsync("PersonalOtp.Issue", result.Outcome.ToString(), cancellationToken);
        }
        return result;
    }

    internal async Task<string?> CompleteAsync(
        TenantRequestContext tenant, PendingChallenge pending, string mobile, string code, Guid? previousSessionId,
        CancellationToken cancellationToken)
    {
        byte[] key = phones.LookupKey(mobile);
        AuthenticationChallenge? challenge = await database.AuthenticationChallenges.AsNoTracking()
            .SingleOrDefaultAsync(x => x.ChallengeId == pending.ChallengeId && x.PurposeCode == Purpose
                && x.PersonalTenantId == tenant.TenantId && x.PersonalPhoneKey == key, cancellationToken);
        if (challenge?.OtpVerifier is not byte[] expected
            || !CryptographicOperations.FixedTimeEquals(challenge.ContextBinding, pending.Binding()))
        {
            await RejectAsync("PersonalOtp.Verify", "CodeRejected", cancellationToken);
            return null;
        }

        await using var transaction = await database.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);
        DbTransaction shared = transaction.GetDbTransaction();
        if (!await challenges.ClaimAttemptAsync(challenge.ChallengeId, cancellationToken))
        {
            await transaction.RollbackAsync(cancellationToken);
            await RejectAsync("PersonalOtp.Verify", "CodeRejected", cancellationToken);
            return null;
        }

        if (!CryptographicOperations.FixedTimeEquals(expected, codes.Verifier(challenge.ChallengeId, code))
            || !await challenges.ConsumeAsync(challenge.ChallengeId, cancellationToken))
        {
            bool locked = await database.AuthenticationChallenges.AsNoTracking()
                .AnyAsync(x => x.ChallengeId == challenge.ChallengeId && x.CooldownUntil != null, cancellationToken);
            await AuditChallengeAsync(shared, tenant.TenantId, challenge.ChallengeId, null, locked ? "Locked" : "CodeRejected",
                cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return null;
        }

        Guid? accountId = await ResolveAccountAsync(key, mobile, challenge.IssuedAt, shared, cancellationToken);
        await AuditChallengeAsync(shared, tenant.TenantId, challenge.ChallengeId, accountId,
            accountId is null ? "NoEligibleAccount" : "Consumed", cancellationToken);
        string? reference = null;
        if (accountId is Guid account)
        {
            if (previousSessionId is Guid previous)
            {
                await sessions.CloseInTransactionAsync(shared, previous, "Rotated", "SignedInAgain", cancellationToken);
            }
            reference = await sessions.IssueInTransactionAsync(
                shared, account, null, null, AuthLevels.Otp, cancellationToken, tenant.TenantId);
        }
        await transaction.CommitAsync(cancellationToken);
        return reference;
    }

    private async Task<Guid?> ResolveAccountAsync(
        byte[] key, string mobile, DateTimeOffset issuedAt, DbTransaction transaction, CancellationToken cancellationToken)
    {
        // The serializable transaction holds the matching key range until the session is committed.
        // Historical-only and ambiguous numbers require the approved recovery process. A number that an
        // administrator typed for new staff claims nothing until its owner has proved it.
        var bindings = await database.PhoneCredentials.FromSql($"""
            SELECT * FROM dbo.Iam_PhoneCredential WITH (UPDLOCK, HOLDLOCK)
            WHERE NormalizedPhoneKey = {key} AND VerifiedAt IS NOT NULL
            """).AsNoTracking()
            .Select(x => new { x.AccountId, x.BindingState, x.RevokedAt, x.VerifiedAt, x.ValidFrom })
            .ToListAsync(cancellationToken);
        if (bindings.Count > 0)
        {
            var live = bindings.Where(x => x.RevokedAt == null && x.BindingState is "Current" or "Conflicted").ToList();
            if (live is not [{ BindingState: "Current", VerifiedAt: { } verifiedAt } binding] || verifiedAt > issuedAt
                || binding.ValidFrom > issuedAt)
            {
                return null;
            }
            return await database.Accounts.AnyAsync(
                x => x.AccountId == binding.AccountId && x.AccountStatus == Active, cancellationToken)
                ? binding.AccountId
                : null;
        }

        Guid accountId = Guid.NewGuid();
        Guid phoneId = Guid.NewGuid();
        DateTimeOffset now = clock.GetUtcNow();
        database.Accounts.Add(new Account
        {
            AccountId = accountId, AccountStatus = Active, CreatedAt = now, SecurityGeneration = 1,
        });
        database.PhoneCredentials.Add(new PhoneCredential
        {
            PhoneCredentialId = phoneId, AccountId = accountId, NormalizedPhoneKey = key,
            ProtectedPhone = phones.Protect(phoneId, mobile), BindingState = "Current", VerifiedAt = now, ValidFrom = now,
        });
        await database.SaveChangesAsync(cancellationToken);
        await audit.AppendAsync(transaction,
            new AuditEffect("PersonalAccount.Create", accountId, null, null, "Account", accountId)
            {
                AuditKind = "SecurityEvent",
            }, cancellationToken);
        return accountId;
    }

    private Task AuditChallengeAsync(DbTransaction transaction, Guid tenantId, Guid challengeId, Guid? accountId, string outcome,
        CancellationToken cancellationToken) => audit.AppendAsync(transaction,
        new AuditEffect("PersonalOtp.Verify", accountId, tenantId, null, "AuthenticationChallenge", challengeId)
        {
            AuditKind = "SecurityEvent",
            ServiceActor = accountId is null ? "AnonymousCaller" : null,
            OutcomeCode = outcome,
        }, cancellationToken);

    private Task RejectAsync(string action, string outcome, CancellationToken cancellationToken) =>
        audit.RecordRefusalAsync(new AuditRefusal(action, outcome, null), cancellationToken);
}
