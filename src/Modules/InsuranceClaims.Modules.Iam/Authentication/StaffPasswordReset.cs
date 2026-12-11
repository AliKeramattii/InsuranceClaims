using System.Data.Common;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Iam.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace InsuranceClaims.Modules.Iam.Authentication;

/// <remarks>
/// What needs the database is taken from <c>services</c> only when it is used, so that a command run
/// where there is no connection string can still say why it refuses.
/// </remarks>
internal sealed class StaffPasswordReset(
    IServiceProvider services,
    Passwords passwords,
    OtpCodes codes,
    IOtpDelivery delivery,
    TimeProvider clock) : IStaffPasswordReset
{
    private const string ResetAction = "Staff.ResetPassword";
    private const string SessionAction = "Session.Closed";
    private const string SessionReason = "PasswordReset";
    private const string ServiceActor = "PasswordResetCommand";
    private const string Active = "Active";

    public IReadOnlyList<string> MissingConfiguration
    {
        get
        {
            List<string> missing = [];
            if (!delivery.IsConfigured)
            {
                missing.Add("an OTP delivery provider");
            }

            if (!codes.IsConfigured)
            {
                missing.Add(OtpCodes.KeySetting);
            }

            return missing;
        }
    }

    public async Task<PendingPasswordReset?> SendPhoneCodeAsync(
        string loginIdentifier, string newPassword, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(loginIdentifier);
        ArgumentNullException.ThrowIfNull(newPassword);

        IamDbContext accounts = services.GetRequiredService<IamDbContext>();
        string key = StaffSignIn.NormalizeLogin(loginIdentifier);
        var credential = await (
            from staff in accounts.StaffCredentials.AsNoTracking()
            join account in accounts.Accounts on staff.AccountId equals account.AccountId
            where staff.LoginIdentifierKey == key && staff.RevokedAt == null && staff.CredentialState == Active
                && account.AccountStatus == Active
            select new { staff.StaffCredentialId, staff.AccountId })
            .SingleOrDefaultAsync(cancellationToken);
        if (credential is null)
        {
            return null;
        }

        PhoneCredential? phone = await accounts.PhoneCredentials.AsNoTracking()
            .Where(x => x.AccountId == credential.AccountId && x.BindingState == "Current"
                && x.VerifiedAt != null && x.RevokedAt == null)
            .OrderByDescending(x => x.VerifiedAt)
            .FirstOrDefaultAsync(cancellationToken);
        if (phone is null)
        {
            return null;
        }

        string code = OtpCodes.NewCode();
        DateTimeOffset expiresAt = clock.GetUtcNow() + AuthenticationPolicy.OtpLifetime;
        PendingPasswordReset reset = new(
            credential.AccountId, credential.StaffCredentialId, passwords.Hash(newPassword), code, expiresAt, clock);

        await delivery.DeliverAsync(
            new OtpDeliveryRequest(phone.PhoneCredentialId, phone.ProtectedPhone, code, expiresAt),
            cancellationToken);
        return reset;
    }

    public async Task<bool> ApplyAsync(
        DbTransaction transaction, PendingPasswordReset reset, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(transaction);
        ArgumentNullException.ThrowIfNull(reset);
        if (!reset.PhoneConfirmed)
        {
            throw new InvalidOperationException("The phone has not been confirmed.");
        }

        DbConnection connection = transaction.Connection
            ?? throw new InvalidOperationException("The transaction has already ended.");
        await using IamDbContext database = IamDbContext.Create(connection);
        await database.Database.UseTransactionAsync(transaction, cancellationToken);
        DateTimeOffset now = clock.GetUtcNow();
        IAuditTrail audit = services.GetRequiredService<IAuditTrail>();
        IStaffMembershipDirectory directory = services.GetRequiredService<IStaffMembershipDirectory>();

        // The account first: its new generation voids even a session that is being created right now.
        int account = await database.Accounts
            .Where(x => x.AccountId == reset.AccountId && x.AccountStatus == Active)
            .ExecuteUpdateAsync(
                set => set.SetProperty(x => x.SecurityGeneration, x => x.SecurityGeneration + 1),
                cancellationToken);
        int credential = await database.StaffCredentials
            .Where(x => x.StaffCredentialId == reset.StaffCredentialId && x.AccountId == reset.AccountId
                && x.RevokedAt == null && x.CredentialState == Active)
            .ExecuteUpdateAsync(
                set => set
                    .SetProperty(x => x.PasswordVerifier, reset.PasswordVerifier)
                    .SetProperty(x => x.FailedSignInCount, 0)
                    .SetProperty(x => x.LockedUntil, (DateTimeOffset?)null)
                    .SetProperty(x => x.ChangedAt, now),
                cancellationToken);
        if (account != 1 || credential != 1)
        {
            return false;
        }

        // A sign-in begun with the old password must not be finished.
        await database.AuthenticationChallenges
            .Where(x => x.AccountId == reset.AccountId && x.ChallengeState == Active)
            .ExecuteUpdateAsync(set => set.SetProperty(x => x.ChallengeState, "Revoked"), cancellationToken);

        var sessions = await database.ReferenceSessions.AsNoTracking()
            .Where(x => x.AccountId == reset.AccountId && x.SessionState == Active)
            .Select(x => new { x.SessionId, x.ActingOrganizationId })
            .ToListAsync(cancellationToken);
        foreach (var session in sessions)
        {
            await database.ReferenceSessions
                .Where(x => x.SessionId == session.SessionId)
                .ExecuteUpdateAsync(
                    set => set
                        .SetProperty(x => x.SessionState, "Revoked")
                        .SetProperty(x => x.RevokedAt, now)
                        .SetProperty(x => x.RevocationReasonCode, SessionReason),
                    cancellationToken);

            Guid? tenantId = session.ActingOrganizationId is Guid organization
                ? await directory.FindTenantAsync(organization, cancellationToken)
                : null;
            await audit.AppendAsync(
                transaction,
                new AuditEffect(
                    SessionAction, null, tenantId, session.ActingOrganizationId, "Session", session.SessionId)
                {
                    AuditKind = "SecurityEvent",
                    OutcomeCode = SessionReason,
                    ServiceActor = ServiceActor,
                },
                cancellationToken);
        }

        // No account did this: the operator ran a command on the server.
        await audit.AppendAsync(
            transaction,
            new AuditEffect(ResetAction, null, null, null, "Account", reset.AccountId)
            {
                AuditKind = "SecurityAdministration",
                ServiceActor = ServiceActor,
            },
            cancellationToken);
        return true;
    }
}
