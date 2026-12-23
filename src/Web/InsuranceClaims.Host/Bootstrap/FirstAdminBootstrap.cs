using System.Data;
using System.Data.Common;
using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.Data.SqlClient;

namespace InsuranceClaims.Host.Bootstrap;

internal enum BootstrapResult
{
    /// <summary>The administrator exists now.</summary>
    Created,

    /// <summary>The command may not run here, or has already run.</summary>
    Refused,

    /// <summary>What was typed did not allow it to go on. Nothing was changed.</summary>
    Cancelled,

    /// <summary>Something broke. The transaction was not confirmed.</summary>
    Failed,
}

/// <summary>
/// The one-time creation of the first brokerage administrator (ADR-254). Everything is written in one
/// transaction under a database lock, with its audit records, and only while no administrator has ever
/// existed. Nothing typed here is printed, logged or audited.
/// </summary>
internal sealed class FirstAdminBootstrap(
    IStaffEnrollment enrollment,
    IFirstBrokerage brokerages,
    IAuditTrail audit,
    IAuditHistory auditHistory,
    IConfiguration configuration)
{
    internal const string AdminAction = "Bootstrap.FirstBrokerageAdmin";
    internal const string BrokerAction = "Bootstrap.BrokerRoleGrant";
    internal const string MemberAdministrationAction = "Bootstrap.MemberAdministrationGrant";
    internal const string ServiceActor = "BootstrapCommand";

    internal const int MinimumPasswordLength = 12;
    internal const int MaximumPasswordLength = 128;

    private const string LockName = "InsuranceClaims.Bootstrap";
    private const string AlreadyDone =
        "Refused: a brokerage administrator has already been created. This command runs only once.";

    internal async Task<BootstrapResult> RunAsync(IOperatorConsole console, CancellationToken cancellationToken)
    {
        if (!console.IsInteractive)
        {
            console.WriteLine("Refused: run this in an interactive terminal. Redirected input or output is not accepted.");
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
            // Asked early so nobody types a password for nothing; asked again under the lock.
            if (await IsAlreadyDoneAsync(connectionString, cancellationToken))
            {
                console.WriteLine(AlreadyDone);
                return BootstrapResult.Refused;
            }

            return await CollectAndCreateAsync(console, connectionString, cancellationToken);
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            // Only the type and number: a message may repeat a value that was typed.
            console.WriteLine(failure is SqlException or { InnerException: SqlException }
                ? $"Failed: SQL Server error {((failure as SqlException) ?? (SqlException)failure.InnerException!).Number}. Was 'migrate-database' run?"
                : $"Failed: {failure.GetType().Name}.");
            console.WriteLine("Nothing was confirmed. Running the command again is safe.");
            return BootstrapResult.Failed;
        }
    }

    private async Task<BootstrapResult> CollectAndCreateAsync(
        IOperatorConsole console, string connectionString, CancellationToken cancellationToken)
    {
        string name = console.Ask("Brokerage name").Trim();
        if (name.Length is 0 or > 200)
        {
            return Cancel(console, "The brokerage name needs 1 to 200 characters.");
        }

        string login = console.Ask("Administrator login (for example an email address)").Trim();
        if (login.Length is 0 or > 256 || login.Any(char.IsWhiteSpace))
        {
            return Cancel(console, "The login needs 1 to 256 characters and no spaces.");
        }

        string password = console.AskSecret("Password");
        if (password.Length is < MinimumPasswordLength or > MaximumPasswordLength)
        {
            return Cancel(console, $"The password needs {MinimumPasswordLength} to {MaximumPasswordLength} characters.");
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

        return await CreateAsync(console, connectionString, name, pending, cancellationToken);
    }

    private async Task<BootstrapResult> CreateAsync(
        IOperatorConsole console,
        string connectionString,
        string name,
        PendingEnrollment pending,
        CancellationToken cancellationToken)
    {
        await using SqlConnection connection = new(connectionString);
        await connection.OpenAsync(cancellationToken);
        // Disposed without a commit, it rolls everything back.
        await using DbTransaction transaction =
            await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);

        await LockAsync(transaction, cancellationToken);
        if (await IsAlreadyDoneAsync(transaction, cancellationToken))
        {
            console.WriteLine(AlreadyDone);
            return BootstrapResult.Refused;
        }

        await enrollment.CreateAccountAsync(transaction, pending, cancellationToken);
        NewBrokerage brokerage = await brokerages.CreateAsync(transaction, pending.AccountId, name, cancellationToken);
        await audit.AppendAsync(transaction, Evidence(AdminAction, brokerage, brokerage.AdminGrantId), cancellationToken);

        Guid brokerGrantId = await brokerages.GrantBrokerCaseAccessAsync(transaction, brokerage, cancellationToken);
        await audit.AppendAsync(transaction, Evidence(BrokerAction, brokerage, brokerGrantId), cancellationToken);

        foreach (AdministratorGrant grant in
            await brokerages.GrantMemberAdministrationAsync(transaction, pending.AccountId, cancellationToken))
        {
            await audit.AppendAsync(
                transaction, Evidence(MemberAdministrationAction, brokerage, grant.RoleGrantId), cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        console.WriteLine("Done. The brokerage administrator was created, with a separate broker role for cases.");
        return BootstrapResult.Created;
    }

    /// <summary>No account did this: the operator ran a command on the server.</summary>
    private static AuditEffect Evidence(string action, NewBrokerage brokerage, Guid grantId) =>
        new(action, null, brokerage.TenantId, brokerage.OrganizationId, "RoleGrant", grantId)
        {
            AuditKind = "SecurityAdministration",
            ServiceActor = ServiceActor,
        };

    private async Task<bool> IsAlreadyDoneAsync(string connectionString, CancellationToken cancellationToken)
    {
        await using SqlConnection connection = new(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using DbTransaction transaction = await connection.BeginTransactionAsync(cancellationToken);
        return await IsAlreadyDoneAsync(transaction, cancellationToken);
    }

    private async Task<bool> IsAlreadyDoneAsync(DbTransaction transaction, CancellationToken cancellationToken) =>
        await brokerages.HasAdministratorAsync(transaction, cancellationToken)
        || await auditHistory.HasRecordAsync(transaction, AdminAction, cancellationToken);

    /// <summary>Held until the transaction ends, so two runs cannot both find no administrator.</summary>
    internal static async Task LockAsync(DbTransaction transaction, CancellationToken cancellationToken)
    {
        await using DbCommand command = transaction.Connection!.CreateCommand();
        command.Transaction = transaction;
        command.CommandText =
            """
            DECLARE @result int;
            EXEC @result = sys.sp_getapplock
                @Resource = @resource, @LockMode = N'Exclusive', @LockOwner = N'Transaction', @LockTimeout = 15000;
            SELECT @result;
            """;
        DbParameter resource = command.CreateParameter();
        resource.ParameterName = "@resource";
        resource.Value = LockName;
        command.Parameters.Add(resource);

        if (await command.ExecuteScalarAsync(cancellationToken) is not int result || result < 0)
        {
            throw new TimeoutException("The bootstrap lock is held by another run.");
        }
    }

    private static BootstrapResult Cancel(IOperatorConsole console, string reason)
    {
        console.WriteLine($"Stopped: {reason} Nothing was changed.");
        return BootstrapResult.Cancelled;
    }
}
