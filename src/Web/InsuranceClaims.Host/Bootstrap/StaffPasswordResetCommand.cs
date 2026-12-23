using System.Data;
using System.Data.Common;
using InsuranceClaims.Modules.Iam.Contracts;
using Microsoft.Data.SqlClient;

namespace InsuranceClaims.Host.Bootstrap;

internal enum PasswordResetResult
{
    /// <summary>The new password is in force.</summary>
    Reset,

    /// <summary>The command may not run here.</summary>
    Refused,

    /// <summary>What was typed did not allow it to go on. Nothing was changed.</summary>
    Cancelled,

    /// <summary>Something broke. The transaction was not confirmed.</summary>
    Failed,
}

/// <summary>
/// Sets a new password for one staff login, for someone no administrator can reset. Whoever holds the
/// verified phone proves it with a one-time code, and everything is written in one transaction with its
/// audit records. Outside Development it needs a deployment administrator, whose Windows identifier is
/// audited; a platform administrator also needs the owner's approval (ADR-083). Nothing typed here is
/// printed, logged or audited, except the reference of that approval.
/// </summary>
internal sealed class StaffPasswordResetCommand(
    IStaffPasswordReset passwordReset,
    IConfiguration configuration,
    IHostEnvironment environment)
{
    internal async Task<PasswordResetResult> RunAsync(
        IOperatorConsole console, CancellationToken cancellationToken, string? operatorId = null)
    {
        if (!environment.IsDevelopment() && operatorId is null)
        {
            console.WriteLine($"Refused: outside Development, {OperatorCommands.ResetPasswordVerb} needs {OperatorCommands.OperatorRule}.");
            return PasswordResetResult.Refused;
        }

        if (!console.IsInteractive)
        {
            console.WriteLine("Refused: run this in an interactive terminal. Redirected input or output is not accepted.");
            return PasswordResetResult.Refused;
        }

        if (passwordReset.MissingConfiguration is { Count: > 0 } missing)
        {
            console.WriteLine($"Refused: not configured: {string.Join(", ", missing)}.");
            return PasswordResetResult.Refused;
        }

        if (TargetDatabase.Confirm(configuration, console) is not string connectionString)
        {
            return PasswordResetResult.Cancelled;
        }

        try
        {
            return await CollectAndResetAsync(console, connectionString, operatorId, cancellationToken);
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            // Only the type and number: a message may repeat a value that was typed.
            console.WriteLine(failure is SqlException or { InnerException: SqlException }
                ? $"Failed: SQL Server error {((failure as SqlException) ?? (SqlException)failure.InnerException!).Number}. Was 'migrate-database' run?"
                : $"Failed: {failure.GetType().Name}.");
            console.WriteLine("Nothing was confirmed. Running the command again is safe.");
            return PasswordResetResult.Failed;
        }
    }

    private async Task<PasswordResetResult> CollectAndResetAsync(
        IOperatorConsole console, string connectionString, string? operatorId, CancellationToken cancellationToken)
    {
        string login = console.Ask("Staff login to reset").Trim();
        if (login.Length is 0 or > 256 || login.Any(char.IsWhiteSpace))
        {
            return Cancel(console, "The login needs 1 to 256 characters and no spaces.");
        }

        string password = console.AskSecret("New password");
        if (password.Length is < FirstAdminBootstrap.MinimumPasswordLength
            or > FirstAdminBootstrap.MaximumPasswordLength)
        {
            return Cancel(
                console,
                $"The password needs {FirstAdminBootstrap.MinimumPasswordLength} to {FirstAdminBootstrap.MaximumPasswordLength} characters.");
        }

        if (!string.Equals(password, console.AskSecret("New password again"), StringComparison.Ordinal))
        {
            return Cancel(console, "The two passwords differ.");
        }

        if (await passwordReset.SendPhoneCodeAsync(login, password, cancellationToken)
            is not PendingPasswordReset pending)
        {
            return Cancel(console, "No active staff account with a verified phone has that login.");
        }

        console.WriteLine("A one-time code was sent to the verified phone of that account. It is valid for 5 minutes.");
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

        Guid? approval = null;
        if (pending.IsPlatformAdministrator)
        {
            console.WriteLine("This is a platform administrator. The platform owner must have approved the reset.");
            approval = OperatorCommands.AskReference(console, "Owner approval reference (UUID)");
            if (approval is null)
            {
                return Cancel(console, "A valid reference is required.");
            }
        }

        await using SqlConnection connection = new(connectionString);
        await connection.OpenAsync(cancellationToken);
        // Disposed without a commit, it rolls everything back.
        await using DbTransaction transaction =
            await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        if (!await passwordReset.ApplyAsync(transaction, pending, cancellationToken, operatorId, approval))
        {
            return Cancel(console, "The account can no longer be reset.");
        }

        await transaction.CommitAsync(cancellationToken);
        console.WriteLine("Done. The password was changed, the lock cleared and every session of the account ended.");
        return PasswordResetResult.Reset;
    }

    private static PasswordResetResult Cancel(IOperatorConsole console, string reason)
    {
        console.WriteLine($"Stopped: {reason} Nothing was changed.");
        return PasswordResetResult.Cancelled;
    }
}
