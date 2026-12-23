using System.Data;
using System.Data.Common;
using InsuranceClaims.Modules.Iam.Contracts;
using Microsoft.Data.SqlClient;

namespace InsuranceClaims.Host.Bootstrap;

internal enum StaffAccountResult
{
    /// <summary>The account exists now.</summary>
    Created,

    /// <summary>The command may not run here.</summary>
    Refused,

    /// <summary>What was typed did not allow it to go on. Nothing was changed.</summary>
    Cancelled,

    /// <summary>Something broke. The transaction was not confirmed.</summary>
    Failed,
}

/// <summary>
/// Creates a staff account with a verified phone and no membership, for someone no administrator can
/// create: the first administrator of a further organization. A platform administrator then assigns it.
/// Outside Development it needs a deployment administrator, whose Windows identifier is audited.
/// Nothing typed here is printed, logged or audited.
/// </summary>
internal sealed class StaffAccountCommand(
    IStaffEnrollment enrollment,
    IStaffAccountDirectory accounts,
    IAuditTrail audit,
    IConfiguration configuration,
    IHostEnvironment environment)
{
    internal const string Action = "Staff.CreateAccount";
    internal const string ServiceActor = "StaffAccountCommand";

    internal async Task<StaffAccountResult> RunAsync(
        IOperatorConsole console, CancellationToken cancellationToken, string? operatorId = null)
    {
        if (!environment.IsDevelopment() && operatorId is null)
        {
            console.WriteLine($"Refused: outside Development, {OperatorCommands.CreateStaffAccountVerb} needs {OperatorCommands.OperatorRule}.");
            return StaffAccountResult.Refused;
        }

        if (!console.IsInteractive)
        {
            console.WriteLine("Refused: run this in an interactive terminal. Redirected input or output is not accepted.");
            return StaffAccountResult.Refused;
        }

        if (enrollment.MissingConfiguration is { Count: > 0 } missing)
        {
            console.WriteLine($"Refused: not configured: {string.Join(", ", missing)}.");
            return StaffAccountResult.Refused;
        }

        if (TargetDatabase.Confirm(configuration, console) is not string connectionString)
        {
            return StaffAccountResult.Cancelled;
        }

        try
        {
            return await CollectAndCreateAsync(console, connectionString, operatorId, cancellationToken);
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            // Only the type and number: a message may repeat a value that was typed.
            console.WriteLine(failure is SqlException or { InnerException: SqlException }
                ? $"Failed: SQL Server error {((failure as SqlException) ?? (SqlException)failure.InnerException!).Number}. Was 'migrate-database' run?"
                : $"Failed: {failure.GetType().Name}.");
            console.WriteLine("Nothing was confirmed. Running the command again is safe.");
            return StaffAccountResult.Failed;
        }
    }

    private async Task<StaffAccountResult> CollectAndCreateAsync(
        IOperatorConsole console, string connectionString, string? operatorId, CancellationToken cancellationToken)
    {
        string login = console.Ask("Staff login (for example an email address)").Trim();
        if (login.Length is 0 or > 256 || login.Any(char.IsWhiteSpace))
        {
            return Cancel(console, "The login needs 1 to 256 characters and no spaces.");
        }

        if (await accounts.IsLoginInUseAsync(login, cancellationToken))
        {
            return Cancel(console, "That login is already in use.");
        }

        string password = console.AskSecret("Password");
        if (password.Length is < FirstAdminBootstrap.MinimumPasswordLength
            or > FirstAdminBootstrap.MaximumPasswordLength)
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

        await using SqlConnection connection = new(connectionString);
        await connection.OpenAsync(cancellationToken);
        // Disposed without a commit, it rolls everything back.
        await using DbTransaction transaction =
            await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        await enrollment.CreateAccountAsync(transaction, pending, cancellationToken);
        // No account did this: the operator ran a command on the server.
        await audit.AppendAsync(
            transaction,
            new AuditEffect(Action, null, null, null, "Account", pending.AccountId)
            {
                AuditKind = "SecurityAdministration",
                ServiceActor = operatorId ?? ServiceActor,
            },
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        console.WriteLine("Done. The staff account was created. It belongs to no brokerage yet.");
        return StaffAccountResult.Created;
    }

    private static StaffAccountResult Cancel(IOperatorConsole console, string reason)
    {
        console.WriteLine($"Stopped: {reason} Nothing was changed.");
        return StaffAccountResult.Cancelled;
    }
}
