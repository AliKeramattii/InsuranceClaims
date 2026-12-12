using System.Data;
using System.Data.Common;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.Data.SqlClient;

namespace InsuranceClaims.Host.Bootstrap;

internal enum MemberAdministrationResult
{
    /// <summary>The administrator holds the rights now.</summary>
    Granted,

    /// <summary>The administrator held them already. Nothing was changed.</summary>
    AlreadyHeld,

    /// <summary>The command may not run here.</summary>
    Refused,

    /// <summary>What was typed did not allow it to go on. Nothing was changed.</summary>
    Cancelled,

    /// <summary>Something broke. The transaction was not confirmed.</summary>
    Failed,
}

/// <summary>
/// Gives an existing brokerage administrator the rights of member administration, for a brokerage
/// made before the bootstrap command gave them itself. Development only. The grant and its audit
/// record are written in one transaction.
/// </summary>
internal sealed class MemberAdministrationCommand(
    IFirstBrokerage brokerages,
    IStaffAccountDirectory accounts,
    IAuditTrail audit,
    IConfiguration configuration,
    IHostEnvironment environment)
{
    internal const string Action = "Admin.GrantMemberAdministration";
    internal const string ServiceActor = "MemberAdministrationCommand";

    private const string NoAdministrator = "No active brokerage administrator has that login.";

    internal async Task<MemberAdministrationResult> RunAsync(
        IOperatorConsole console, CancellationToken cancellationToken)
    {
        if (!environment.IsDevelopment())
        {
            console.WriteLine($"Refused: {OperatorCommands.GrantMemberAdministrationVerb} runs only in Development.");
            return MemberAdministrationResult.Refused;
        }

        if (!console.IsInteractive)
        {
            console.WriteLine("Refused: run this in an interactive terminal. Redirected input or output is not accepted.");
            return MemberAdministrationResult.Refused;
        }

        if (TargetDatabase.Confirm(configuration, console) is not string connectionString)
        {
            return MemberAdministrationResult.Cancelled;
        }

        try
        {
            return await GrantAsync(console, connectionString, cancellationToken);
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            console.WriteLine(failure is SqlException or { InnerException: SqlException }
                ? $"Failed: SQL Server error {((failure as SqlException) ?? (SqlException)failure.InnerException!).Number}. Was 'migrate-database' run?"
                : $"Failed: {failure.GetType().Name}.");
            console.WriteLine("Nothing was confirmed. Running the command again is safe.");
            return MemberAdministrationResult.Failed;
        }
    }

    private async Task<MemberAdministrationResult> GrantAsync(
        IOperatorConsole console, string connectionString, CancellationToken cancellationToken)
    {
        string login = console.Ask("Administrator login").Trim();
        if (login.Length is 0 or > 256 || login.Any(char.IsWhiteSpace))
        {
            return Cancel(console, "The login needs 1 to 256 characters and no spaces.");
        }

        if (await accounts.FindActiveAccountAsync(login, cancellationToken) is not Guid accountId)
        {
            return Cancel(console, NoAdministrator);
        }

        await using SqlConnection connection = new(connectionString);
        await connection.OpenAsync(cancellationToken);
        // Disposed without a commit, it rolls everything back.
        await using DbTransaction transaction =
            await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        IReadOnlyList<AdministratorGrant> grants =
            await brokerages.GrantMemberAdministrationAsync(transaction, accountId, cancellationToken);
        if (grants.Count == 0)
        {
            return Cancel(console, NoAdministrator);
        }

        if (!grants.Any(x => x.Added))
        {
            console.WriteLine("Nothing to do: the administrator already holds these rights.");
            return MemberAdministrationResult.AlreadyHeld;
        }

        foreach (AdministratorGrant grant in grants.Where(x => x.Added))
        {
            // No account did this: the operator ran a command on the server.
            await audit.AppendAsync(
                transaction,
                new AuditEffect(Action, null, grant.TenantId, grant.OrganizationId, "RoleGrant", grant.RoleGrantId)
                {
                    AuditKind = "SecurityAdministration",
                    ServiceActor = ServiceActor,
                },
                cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        console.WriteLine("Done. The administrator may now read and manage members and assign roles.");
        return MemberAdministrationResult.Granted;
    }

    private static MemberAdministrationResult Cancel(IOperatorConsole console, string reason)
    {
        console.WriteLine($"Stopped: {reason} Nothing was changed.");
        return MemberAdministrationResult.Cancelled;
    }
}
