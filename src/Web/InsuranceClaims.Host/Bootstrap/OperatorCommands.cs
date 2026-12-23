using InsuranceClaims.Host.Persistence;
using InsuranceClaims.Modules.Doc;
using InsuranceClaims.Modules.Iam;
using InsuranceClaims.Modules.Org;
using InsuranceClaims.Shared.Persistence;
using Microsoft.Data.SqlClient;

namespace InsuranceClaims.Host.Bootstrap;

/// <summary>
/// Commands an operator runs on the server instead of starting the web application. They have no
/// endpoint, and take nothing from the command line except the verb and the environment.
/// </summary>
internal static class OperatorCommands
{
    internal const string MigrateVerb = "migrate-database";
    internal const string ScriptVerb = "script-database";
    internal const string BootstrapVerb = "bootstrap-first-admin";
    internal const string BootstrapPlatformVerb = "bootstrap-platform-admin";
    internal const string ResetPasswordVerb = "reset-staff-password";
    internal const string CreateStaffAccountVerb = "create-staff-account";
    internal const string GrantMemberAdministrationVerb = "grant-member-administration";
    internal const string ManageTenantDomainVerb = "manage-tenant-domain";

    internal const string OperatorRule =
        "an interactive member of the '" + TenantDomainDeploymentCommand.AdministratorGroup + "' Windows group";

    /// <summary>A reference to a record kept outside the product, or null if what was typed is none.</summary>
    internal static Guid? AskReference(IOperatorConsole console, string prompt) =>
        Guid.TryParse(console.Ask(prompt).Trim(), out Guid reference) && reference != Guid.Empty ? reference : null;

    /// <summary>A first argument that is not an option is meant as a command, even if misspelled.</summary>
    internal static bool IsCommand(string[] args) => args.Length > 0 && !args[0].StartsWith('-');

    internal static async Task<int> RunAsync(string[] args, IOperatorConsole console)
    {
        bool known = args[0] is MigrateVerb or ScriptVerb or BootstrapVerb or BootstrapPlatformVerb or ResetPasswordVerb
            or CreateStaffAccountVerb or GrantMemberAdministrationVerb or ManageTenantDomainVerb;
        bool onlyEnvironment = args.Length == 1 || (args.Length == 3 && args[1] == "--environment");
        if (!known || !onlyEnvironment)
        {
            // The arguments are not repeated: someone may have typed a secret there.
            console.WriteLine(
                $"Usage: {MigrateVerb} | {ScriptVerb} | {BootstrapVerb} | {BootstrapPlatformVerb} | {ResetPasswordVerb} | {CreateStaffAccountVerb} | "
                + $"{GrantMemberAdministrationVerb} | {ManageTenantDomainVerb}  [--environment Development]");
            return 2;
        }

        WebApplicationBuilder builder = WebApplication.CreateBuilder(args[1..]);
        // The commands report on the console themselves; no log provider receives anything.
        builder.Logging.ClearProviders();
        builder.Services.AddInsuranceClaimsModules(builder.Configuration);
        if (args[0] == ScriptVerb)
        {
            builder.Configuration[$"ConnectionStrings:{ModulePersistence.ConnectionStringName}"] = ModulePersistence.DesignTimeConnectionString;
            await using WebApplication scriptApp = builder.Build();
            await using var scriptScope = scriptApp.Services.CreateAsyncScope();
            console.WriteLine(DatabaseSchema.GenerateIdempotentScript(scriptScope.ServiceProvider));
            return 0;
        }
        if (args[0] == ManageTenantDomainVerb)
        {
            builder.Services.AddTenantDomainDeployment();
        }

        try
        {
            IamModule.EnsureDevProvidersAreAllowed(builder.Configuration, builder.Environment);
            DocModule.EnsureDevProvidersAreAllowed(builder.Configuration, builder.Environment);
        }
        catch (InvalidOperationException refusal)
        {
            console.WriteLine($"Refused: {refusal.Message}");
            return 2;
        }

        await using WebApplication app = builder.Build();
        console.WriteLine($"Environment: {app.Environment.EnvironmentName}");

        if (args[0] == MigrateVerb)
        {
            return await MigrateAsync(app, console);
        }

        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        string? operatorId = TenantDomainDeploymentCommand.AuthorizedWindowsOperator();
        if (args[0] == ManageTenantDomainVerb)
        {
            if (operatorId is null || !console.IsInteractive)
            {
                console.WriteLine("Refused: an interactive member of the deployment administrators group is required.");
                return 2;
            }
            // Approval comes from the installation file, separate from environment and command-line providers.
            using var approvals = new ConfigurationManager();
            approvals.SetBasePath(AppContext.BaseDirectory).AddJsonFile("appsettings.json", optional: true);
            return await ActivatorUtilities.CreateInstance<TenantDomainDeploymentCommand>(scope.ServiceProvider)
                .RunAsync(console, operatorId, approvals, CancellationToken.None);
        }

        if (args[0] == ResetPasswordVerb)
        {
            PasswordResetResult reset = await scope.ServiceProvider.GetRequiredService<StaffPasswordResetCommand>()
                .RunAsync(console, CancellationToken.None, operatorId);
            return reset switch
            {
                PasswordResetResult.Reset => 0,
                PasswordResetResult.Failed => 1,
                _ => 2,
            };
        }

        if (args[0] == CreateStaffAccountVerb)
        {
            StaffAccountResult created = await ActivatorUtilities
                .CreateInstance<StaffAccountCommand>(scope.ServiceProvider)
                .RunAsync(console, CancellationToken.None, operatorId);
            return created switch
            {
                StaffAccountResult.Created => 0,
                StaffAccountResult.Failed => 1,
                _ => 2,
            };
        }

        if (args[0] == GrantMemberAdministrationVerb)
        {
            MemberAdministrationResult granted = await ActivatorUtilities
                .CreateInstance<MemberAdministrationCommand>(scope.ServiceProvider)
                .RunAsync(console, CancellationToken.None);
            return granted switch
            {
                MemberAdministrationResult.Granted or MemberAdministrationResult.AlreadyHeld => 0,
                MemberAdministrationResult.Failed => 1,
                _ => 2,
            };
        }

        BootstrapResult result = args[0] == BootstrapPlatformVerb
            ? await ActivatorUtilities.CreateInstance<PlatformAdminBootstrap>(scope.ServiceProvider)
                .RunAsync(console, operatorId, CancellationToken.None)
            : await scope.ServiceProvider.GetRequiredService<FirstAdminBootstrap>()
                .RunAsync(console, CancellationToken.None);
        return result switch
        {
            BootstrapResult.Created => 0,
            BootstrapResult.Failed => 1,
            _ => 2,
        };
    }

    /// <summary>Brings a development database up to date. Elsewhere, deployment decides how.</summary>
    private static async Task<int> MigrateAsync(WebApplication app, IOperatorConsole console)
    {
        if (!app.Environment.IsDevelopment() || !console.IsInteractive)
        {
            console.WriteLine($"Refused: {MigrateVerb} runs only in Development, in an interactive terminal.");
            return 2;
        }

        if (TargetDatabase.Confirm(app.Configuration, console) is not string connectionString)
        {
            return 2;
        }

        try
        {
            await DatabaseSchema.MigrateAsync(connectionString);
        }
        catch (SqlException failure)
        {
            console.WriteLine($"Failed: SQL Server error {failure.Number}.");
            return 1;
        }

        console.WriteLine("Done. The database is up to date.");
        return 0;
    }
}
