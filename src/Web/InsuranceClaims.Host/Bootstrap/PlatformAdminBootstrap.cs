using System.Data;
using System.Data.Common;
using InsuranceClaims.Modules.Iam.Contracts;
using Microsoft.Data.SqlClient;

namespace InsuranceClaims.Host.Bootstrap;

/// <summary>
/// The one-time creation of the first Platform Super Admin (ADR-058, ADR-083). It needs a deployment
/// administrator at the keyboard and the references of the platform owner's decision, and gives the role
/// only after the password and the code sent to the phone. The account, the grant and the audit record
/// are one transaction under the bootstrap lock, and any earlier grant closes the command for good.
/// The password, phone and code are never printed, logged or audited.
/// </summary>
internal sealed class PlatformAdminBootstrap(
    IStaffEnrollment enrollment,
    IStaffAccountDirectory accounts,
    IFirstPlatformAdministrator administrators,
    IAuditTrail audit,
    IAuditHistory auditHistory,
    IConfiguration configuration)
{
    internal const string Action = "Bootstrap.PlatformSuperAdmin";

    private const string AlreadyDone =
        "Refused: a platform administrator has already been created. This command runs only once. Nothing was changed.";

    internal async Task<BootstrapResult> RunAsync(
        IOperatorConsole console, string? operatorId, CancellationToken cancellationToken)
    {
        if (operatorId is null || !console.IsInteractive)
        {
            console.WriteLine($"Refused: {OperatorCommands.BootstrapPlatformVerb} needs {OperatorCommands.OperatorRule}.");
            return BootstrapResult.Refused;
        }

        if (enrollment.MissingConfiguration is { Count: > 0 } missing)
        {
            console.WriteLine($"Refused: not configured: {string.Join(", ", missing)}.");
            return BootstrapResult.Refused;
        }

        if (TargetDatabase.Confirm(configuration, console) is not string connectionString)
        {
            return BootstrapResult.Cancelled;
        }

        try
        {
            await using SqlConnection connection = new(connectionString);
            await connection.OpenAsync(cancellationToken);
            // Asked early so nobody types a password for nothing; asked again under the lock.
            await using (DbTransaction early = await connection.BeginTransactionAsync(cancellationToken))
            {
                if (await IsAlreadyDoneAsync(early, cancellationToken))
                {
                    console.WriteLine(AlreadyDone);
                    return BootstrapResult.Refused;
                }
            }

            return await CollectAndCreateAsync(console, connection, operatorId, cancellationToken);
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            // Only the type and number: a message may repeat a value that was typed.
            console.WriteLine(failure is SqlException or { InnerException: SqlException }
                ? $"Failed: SQL Server error {((failure as SqlException) ?? (SqlException)failure.InnerException!).Number}. Is the database schema up to date?"
                : $"Failed: {failure.GetType().Name}.");
            console.WriteLine("Nothing was confirmed. Running the command again is safe.");
            return BootstrapResult.Failed;
        }
    }

    private async Task<BootstrapResult> CollectAndCreateAsync(
        IOperatorConsole console, SqlConnection connection, string operatorId, CancellationToken cancellationToken)
    {
        console.WriteLine("The platform owner provides the three references below. They are stored with the role.");
        if (OperatorCommands.AskReference(console, "Authority decision reference (UUID)") is not Guid decision
            || OperatorCommands.AskReference(console, "Owner approval reference (UUID)") is not Guid approval
            || OperatorCommands.AskReference(console, "Identity evidence reference (UUID)") is not Guid identity)
        {
            return Cancel(console, "A valid reference is required.");
        }

        string login = console.Ask("Platform administrator login (for example an email address)").Trim();
        if (login.Length is 0 or > 256 || login.Any(char.IsWhiteSpace))
        {
            return Cancel(console, "The login needs 1 to 256 characters and no spaces.");
        }

        if (await accounts.IsLoginInUseAsync(login, cancellationToken))
        {
            return Cancel(console, "That login is already in use. The platform administrator needs an account of its own.");
        }

        string password = console.AskSecret("Password");
        if (password.Length is < FirstAdminBootstrap.MinimumPasswordLength or > FirstAdminBootstrap.MaximumPasswordLength)
        {
            return Cancel(
                console,
                $"The password needs {FirstAdminBootstrap.MinimumPasswordLength} to {FirstAdminBootstrap.MaximumPasswordLength} characters.");
        }

        if (!string.Equals(password, console.AskSecret("Password again"), StringComparison.Ordinal))
        {
            return Cancel(console, "The two passwords differ.");
        }

        if (enrollment.NormalizePhone(console.AskSecret("Mobile number")) is not string phone)
        {
            return Cancel(console, "That is not a phone number. Use 09xxxxxxxxx or + and the country code.");
        }

        PendingEnrollment pending = await enrollment.SendPhoneCodeAsync(login, password, phone, cancellationToken);
        console.WriteLine("A one-time code was sent for that number. It is valid for 5 minutes.");
        while (!pending.PhoneConfirmed)
        {
            if (!pending.CanStillBeConfirmed)
            {
                return Cancel(console, "The code expired or was wrong too many times.");
            }

            if (!pending.ConfirmPhone(console.Ask("Code").Trim()))
            {
                console.WriteLine("Not accepted.");
            }
        }

        // Disposed without a commit, it rolls everything back.
        await using DbTransaction transaction =
            await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        await FirstAdminBootstrap.LockAsync(transaction, cancellationToken);
        if (await IsAlreadyDoneAsync(transaction, cancellationToken))
        {
            console.WriteLine(AlreadyDone);
            return BootstrapResult.Refused;
        }

        await enrollment.CreateAccountAsync(transaction, pending, cancellationToken);
        Guid grantId = await administrators.GrantAsync(
            transaction, pending.AccountId, new PlatformAuthorityReferences(decision, approval, identity), cancellationToken);
        await audit.AppendAsync(
            transaction,
            new AuditEffect(Action, null, null, null, "PlatformRoleGrant", grantId)
            {
                AuditKind = "SecurityAdministration",
                ServiceActor = operatorId,
            },
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        console.WriteLine("Done. The platform administrator was created. Every sign-in needs the password and a code.");
        return BootstrapResult.Created;
    }

    /// <summary>Any grant, also one that was revoked since, and the audit record, which cannot be deleted.</summary>
    private async Task<bool> IsAlreadyDoneAsync(DbTransaction transaction, CancellationToken cancellationToken) =>
        await administrators.ExistsAsync(transaction, cancellationToken)
        || await auditHistory.HasRecordAsync(transaction, Action, cancellationToken);

    private static BootstrapResult Cancel(IOperatorConsole console, string reason)
    {
        console.WriteLine($"Stopped: {reason} Nothing was changed.");
        return BootstrapResult.Cancelled;
    }
}
