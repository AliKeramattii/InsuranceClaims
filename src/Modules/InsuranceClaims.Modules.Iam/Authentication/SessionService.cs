using System.Buffers.Text;
using System.Data.Common;
using System.Security.Cryptography;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Iam.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace InsuranceClaims.Modules.Iam.Authentication;

/// <summary>What a valid session stands for, read from the server record on every request.</summary>
internal sealed record SessionIdentity(Guid SessionId, Guid AccountId, Guid? MembershipId, string AuthLevel, Guid? PlatformGrantId = null);

/// <summary>
/// The server-side session record is the only authority. The browser holds a random reference; the
/// database holds its SHA-256 digest, so a copy of the table cannot be used to sign in. Creating and
/// ending a session are audited in the same transaction; neither the reference nor its digest is.
/// </summary>
internal sealed class SessionService(
    IamDbContext database, TimeProvider clock, IAuditTrail audit, IStaffMembershipDirectory directory, PlatformGrants platformGrants)
{
    private const int ReferenceBytes = 32;

    private const string Active = "Active";

    /// <summary>
    /// Creates a session and returns the reference, which is stored nowhere else. A membership makes
    /// it an organization session; ORG still verifies that membership on every request.
    /// </summary>
    internal async Task<string?> IssueAsync(
        Guid accountId,
        Guid? membershipId,
        Guid? organizationId,
        string authLevel,
        DateTimeOffset verifiedAt,
        CancellationToken cancellationToken,
        TenantRequestContext? destination = null,
        Guid? previousSessionId = null, Guid? platformGrantId = null)
    {
        if (platformGrantId.HasValue && (membershipId.HasValue || organizationId.HasValue || destination is not null
            || authLevel != AuthLevels.Mfa))
        {
            throw new InvalidOperationException("A platform session requires MFA on the shared host.");
        }
        if (destination is not null && (destination.PathScoped || destination.OrganizationId != organizationId))
        {
            throw new InvalidOperationException("The staff session must belong to the verified organization.");
        }

        await using IDbContextTransaction transaction =
            await database.Database.BeginTransactionAsync(cancellationToken);
        DbTransaction shared = transaction.GetDbTransaction();
        if (membershipId is Guid membership && (organizationId is not Guid organization
            || !await directory.LockActiveAsync(accountId, membership, organization, verifiedAt, shared, cancellationToken)))
        {
            return null;
        }
        if (previousSessionId is Guid previous)
        {
            await CloseInTransactionAsync(shared, previous, "Rotated", "SignedInAgain", cancellationToken);
        }

        string reference = await IssueInTransactionAsync(
            shared, accountId, membershipId, organizationId, authLevel, cancellationToken,
            staffTenantId: destination?.TenantId, platformGrantId: platformGrantId);
        await transaction.CommitAsync(cancellationToken);
        return reference;
    }

    internal async Task<string> IssueInTransactionAsync(
        DbTransaction transaction, Guid accountId, Guid? membershipId, Guid? organizationId, string authLevel,
        CancellationToken cancellationToken, Guid? personalTenantId = null, Guid? staffTenantId = null, Guid? platformGrantId = null)
    {
        int generation = await database.Accounts
            .Where(x => x.AccountId == accountId && x.AccountStatus == Active)
            .Select(x => x.SecurityGeneration)
            .SingleAsync(cancellationToken);

        bool organization = membershipId is not null;
        DateTimeOffset now = clock.GetUtcNow();
        byte[] reference = RandomNumberGenerator.GetBytes(ReferenceBytes);

        Guid sessionId = Guid.NewGuid();
        Guid? tenantId = personalTenantId ?? staffTenantId ?? await TenantOfAsync(organizationId, cancellationToken);

        database.ReferenceSessions.Add(new ReferenceSession
        {
            SessionId = sessionId,
            ReferenceVerifier = SHA256.HashData(reference),
            AccountId = accountId,
            ContextKind = platformGrantId.HasValue ? "Platform" : organization ? "Organization" : "Personal",
            PlatformGrantId = platformGrantId,
            MembershipId = membershipId,
            ActingOrganizationId = organizationId,
            PersonalTenantId = personalTenantId,
            StaffTenantId = staffTenantId,
            SessionGeneration = 1,
            AccountGenerationAtIssue = generation,
            AuthLevel = authLevel,
            EstablishedAt = now,
            AbsoluteExpiresAt = now + (platformGrantId.HasValue
                ? AuthenticationPolicy.PlatformSessionLifetime
                : organization ? AuthenticationPolicy.OrganizationSessionLifetime : AuthenticationPolicy.PersonalSessionLifetime),
            LastQualifyingActivityAt = now,
            IdleExpiresAt = now + IdleLimit(organization, platformGrantId.HasValue),
            SessionState = Active,
        });
        await database.SaveChangesAsync(cancellationToken);
        await audit.AppendAsync(
            transaction,
            new AuditEffect("Session.SignIn", accountId, tenantId, organizationId, "Session", sessionId)
            {
                AuditKind = "SecurityEvent",
                OutcomeCode = authLevel,
            },
            cancellationToken);
        return Base64Url.EncodeToString(reference);
    }

    /// <summary>
    /// Returns the identity only if the session and its account are valid now, and counts the request
    /// as activity. A session that fails is closed so that it can never become valid again.
    /// </summary>
    internal async Task<SessionIdentity?> ValidateAsync(
        string reference, bool personal, TenantRequestContext? destination, CancellationToken cancellationToken)
    {
        if ((personal && destination is null) || (!personal && destination?.PathScoped == true)
            || !TryDigest(reference, out byte[] verifier))
        {
            return null;
        }

        Guid? personalTenantId = personal ? destination?.TenantId : null;
        Guid? staffTenantId = personal ? null : destination?.TenantId;
        Guid? staffOrganizationId = personal ? null : destination?.OrganizationId;
        bool allowPlatform = !personal && destination is null;
        var found = await (
            from session in database.ReferenceSessions.AsNoTracking()
            join account in database.Accounts on session.AccountId equals account.AccountId
            where session.ReferenceVerifier == verifier
                && (personal ? session.ContextKind == "Personal"
                    : session.ContextKind == "Organization" || (allowPlatform && session.ContextKind == "Platform"))
                && session.PersonalTenantId == personalTenantId
                && session.StaffTenantId == staffTenantId
                && (staffOrganizationId == null || session.ActingOrganizationId == staffOrganizationId)
            select new
            {
                session.SessionId,
                session.AccountId,
                session.MembershipId,
                session.AuthLevel,
                session.PlatformGrantId,
                session.SessionState,
                session.AbsoluteExpiresAt,
                session.IdleExpiresAt,
                session.AccountGenerationAtIssue,
                account.AccountStatus,
                account.SecurityGeneration,
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (found is null || found.SessionState != Active)
        {
            return null;
        }

        DateTimeOffset now = clock.GetUtcNow();
        if (now >= found.AbsoluteExpiresAt || now >= found.IdleExpiresAt)
        {
            await CloseAsync(found.SessionId, "Expired", "TimeLimit", cancellationToken);
            return null;
        }

        if (found.AccountStatus != Active || found.SecurityGeneration != found.AccountGenerationAtIssue)
        {
            await CloseAsync(found.SessionId, "Revoked", "AccountChanged", cancellationToken);
            return null;
        }

        if (staffOrganizationId is Guid owner
            && !(await directory.FindActiveAsync(found.AccountId, cancellationToken, owner))
                .Any(x => x.MembershipId == found.MembershipId))
        {
            await CloseAsync(found.SessionId, "Revoked", "MembershipChanged", cancellationToken);
            return null;
        }

        if (found.PlatformGrantId is Guid grantId
            && await platformGrants.FindCurrentAsync(found.AccountId, cancellationToken) != grantId)
        {
            await CloseAsync(found.SessionId, "Revoked", "PlatformAuthorityChanged", cancellationToken);
            return null;
        }

        DateTimeOffset idle = now + IdleLimit(found.MembershipId is not null, found.PlatformGrantId.HasValue);
        DateTimeOffset idleExpiresAt = idle < found.AbsoluteExpiresAt ? idle : found.AbsoluteExpiresAt;
        int extended = await database.ReferenceSessions
            .Where(x => x.SessionId == found.SessionId && x.SessionState == Active)
            .ExecuteUpdateAsync(
                set => set
                    .SetProperty(x => x.LastQualifyingActivityAt, now)
                    .SetProperty(x => x.IdleExpiresAt, idleExpiresAt),
                cancellationToken);

        // Zero means it was revoked while this request was being checked.
        return extended == 1
            ? new SessionIdentity(found.SessionId, found.AccountId, found.MembershipId, found.AuthLevel, found.PlatformGrantId)
            : null;
    }

    /// <summary>Ends an active session. <paramref name="state"/> is Revoked, Rotated or Expired.</summary>
    internal async Task CloseAsync(Guid sessionId, string state, string reason, CancellationToken cancellationToken)
    {
        await using IDbContextTransaction transaction =
            await database.Database.BeginTransactionAsync(cancellationToken);
        await CloseInTransactionAsync(transaction.GetDbTransaction(), sessionId, state, reason, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    internal async Task CloseInTransactionAsync(
        DbTransaction transaction, Guid sessionId, string state, string reason, CancellationToken cancellationToken)
    {
        var session = await database.ReferenceSessions.AsNoTracking()
            .Where(x => x.SessionId == sessionId && x.SessionState == Active)
            .Select(x => new { x.AccountId, x.ActingOrganizationId, x.PersonalTenantId, x.StaffTenantId })
            .SingleOrDefaultAsync(cancellationToken);
        if (session is null)
        {
            return;
        }

        Guid? tenantId = session.PersonalTenantId ?? session.StaffTenantId
            ?? await TenantOfAsync(session.ActingOrganizationId, cancellationToken);
        DateTimeOffset now = clock.GetUtcNow();

        int closed = await database.ReferenceSessions
            .Where(x => x.SessionId == sessionId && x.SessionState == Active)
            .ExecuteUpdateAsync(
                set => set
                    .SetProperty(x => x.SessionState, state)
                    .SetProperty(x => x.RevokedAt, now)
                    .SetProperty(x => x.RevocationReasonCode, reason),
                cancellationToken);

        // Zero means another request closed it first, and recorded that.
        if (closed == 1)
        {
            await audit.AppendAsync(
                transaction,
                new AuditEffect(
                    reason == "SignOut" ? "Session.SignOut" : "Session.Closed",
                    session.AccountId, tenantId, session.ActingOrganizationId, "Session", sessionId)
                {
                    AuditKind = "SecurityEvent",
                    OutcomeCode = reason,
                },
                cancellationToken);
        }
    }

    private async Task<Guid?> TenantOfAsync(Guid? organizationId, CancellationToken cancellationToken) =>
        organizationId is Guid id ? await directory.FindTenantAsync(id, cancellationToken) : null;

    internal async Task CloseAllAsync(
        Guid accountId, Guid initiatingSessionId, bool personal, TenantRequestContext? destination,
        CancellationToken cancellationToken)
    {
        const string Reason = "SignOutAll";
        DateTimeOffset now = clock.GetUtcNow();
        await using IDbContextTransaction transaction = await database.Database.BeginTransactionAsync(
            System.Data.IsolationLevel.Serializable, cancellationToken);
        var sessions = database.ReferenceSessions.Where(x => x.AccountId == accountId && x.SessionState == Active);
        if (destination is not null)
        {
            sessions = personal
                ? sessions.Where(x => x.PersonalTenantId == destination.TenantId)
                : sessions.Where(x => x.StaffTenantId == destination.TenantId
                    && x.ActingOrganizationId == destination.OrganizationId);
        }

        int closed = await sessions
            .ExecuteUpdateAsync(set => set
                .SetProperty(x => x.SessionState, "Revoked")
                .SetProperty(x => x.RevokedAt, now)
                .SetProperty(x => x.RevocationReasonCode, Reason), cancellationToken);
        if (closed > 0)
        {
            await audit.AppendAsync(transaction.GetDbTransaction(),
                new AuditEffect("Session.SignOutAll", accountId, destination?.TenantId,
                    personal ? null : destination?.OrganizationId, "Session", initiatingSessionId)
                {
                    AuditKind = "SecurityEvent",
                    OutcomeCode = Reason,
                }, cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    private static TimeSpan IdleLimit(bool organization, bool platform) => platform
        ? AuthenticationPolicy.PlatformSessionIdle : organization
        ? AuthenticationPolicy.OrganizationSessionIdle
        : AuthenticationPolicy.PersonalSessionIdle;

    private static bool TryDigest(string reference, out byte[] digest)
    {
        digest = [];
        if (reference.Length != Base64Url.GetEncodedLength(ReferenceBytes) || !Base64Url.IsValid(reference))
        {
            return false;
        }

        digest = SHA256.HashData(Base64Url.DecodeFromChars(reference));
        return true;
    }
}
