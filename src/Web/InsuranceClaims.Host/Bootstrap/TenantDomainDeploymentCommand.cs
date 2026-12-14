using System.Buffers.Text;
using System.Security.Principal;
using InsuranceClaims.Host.Security;
using InsuranceClaims.Modules.Org.Contracts;

namespace InsuranceClaims.Host.Bootstrap;

internal sealed class TenantDomainDeploymentCommand(
    ITenantDomainDeployment domains, IConfiguration configuration, DeploymentPathBase pathBase)
{
    internal const string AdministratorGroup = "InsuranceClaims Deployment Administrators";

    internal static string? AuthorizedWindowsOperator()
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }

        using WindowsIdentity identity = WindowsIdentity.GetCurrent();
        string? sid = identity.User?.Value;
        return sid is { Length: > 0 and <= 64 }
            && new WindowsPrincipal(identity).IsInRole($@"{Environment.MachineName}\{AdministratorGroup}") ? sid : null;
    }

    internal async Task<int> RunAsync(IOperatorConsole console, string? operatorId, IConfiguration deploymentApprovals,
        CancellationToken token)
    {
        if (!console.IsInteractive || operatorId is null)
        {
            console.WriteLine("Refused: an interactive member of the deployment administrators group is required.");
            return 2;
        }

        if (TargetDatabase.Confirm(configuration, console) is null)
        {
            return 2;
        }

        string action = console.Ask("Action (inspect, register, activate)").Trim();
        string typedHostname = console.Ask("DNS hostname").Trim();
        if (action is not ("inspect" or "register" or "activate")
            || typedHostname.Length > 254 || TenantHostname.Normalize(typedHostname) is not string hostname
            || !hostname.Contains('.')
            || !Guid.TryParse(console.Ask("Brokerage tenant ID").Trim(), out Guid tenantId) || tenantId == Guid.Empty)
        {
            console.WriteLine("Refused: enter an action, a fully qualified hostname and a brokerage tenant ID.");
            return 2;
        }

        try
        {
            TenantDomainRegistration? result;
            if (action == "activate")
            {
                IConfigurationSection approval = deploymentApprovals.GetSection($"TenantDeployment:Approvals:{hostname}");
                if (!Guid.TryParse(approval["TenantId"], out Guid approvedTenant) || approvedTenant != tenantId
                    || !string.Equals(approval["PathBase"], pathBase.Value.Value, StringComparison.Ordinal)
                    || !Guid.TryParse(approval["Reference"], out Guid approvalId) || approvalId == Guid.Empty
                    || approval["Version"] is not { Length: 11 } version || !Base64Url.IsValid(version)
                    || !IsConfirmed(approval, "DomainChecked") || !IsConfirmed(approval, "HttpsChecked")
                    || !IsConfirmed(approval, "RoutingChecked"))
                {
                    console.WriteLine("Refused: a matching deployment approval for domain, HTTPS and routing is required.");
                    return 2;
                }

                result = await domains.ActivateAsync(tenantId, hostname, version, approvalId, operatorId, token);
            }
            else
            {
                result = action == "register"
                    ? await domains.RegisterAsync(tenantId, hostname, operatorId, token)
                    : await domains.InspectAsync(tenantId, hostname, token);
            }

            if (result is null)
            {
                console.WriteLine("Refused: the name, tenant or approved version is unavailable.");
                return 2;
            }

            console.WriteLine($"Domain: {result.Hostname}");
            console.WriteLine($"Active: {result.IsActive}");
            console.WriteLine($"Version: {result.Version}");
            return 0;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            console.WriteLine($"Failed: {exception.GetType().Name}. Inspect the registration before retrying.");
            return 1;
        }
    }

    private static bool IsConfirmed(IConfiguration approval, string check) =>
        bool.TryParse(approval[check], out bool confirmed) && confirmed;
}
