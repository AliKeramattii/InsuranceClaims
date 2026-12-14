using InsuranceClaims.Host.Bootstrap;
using InsuranceClaims.Host.Security;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace InsuranceClaims.Integration.Tests;

public sealed class TenantDomainDeploymentTests
{
    private const string Hostname = "broker.example.test";
    private const string OperatorId = "S-1-5-21-1-2-3-1001";
    private const string Prefix = "/insuranceclaims";
    private const string Version = "AAAAAAAAB8Q";
    private static readonly Guid TenantId = Guid.NewGuid();
    private static readonly Guid ApprovalId = Guid.NewGuid();
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(null)]
    [InlineData("DomainChecked")]
    [InlineData("HttpsChecked")]
    [InlineData("RoutingChecked")]
    [InlineData("PathBase")]
    [InlineData("TenantId")]
    [InlineData("Reference")]
    [InlineData("Version")]
    public async Task ActivationRequiresAllChecksBoundToTheDeployment(string? missingOrWrong)
    {
        DeploymentStore store = new();
        var settings = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["TenantRouting:PathBase"] = Prefix,
            ["ConnectionStrings:InsuranceClaims"] = "Server=model-only.invalid;Database=InsuranceClaims_Test;Integrated Security=true",
        }).Build();
        var approvalValues = new Dictionary<string, string?>
        {
            ["TenantId"] = TenantId.ToString(),
            ["PathBase"] = Prefix,
            ["Version"] = Version,
            ["Reference"] = ApprovalId.ToString(),
            ["DomainChecked"] = "true",
            ["HttpsChecked"] = "true",
            ["RoutingChecked"] = "true",
        };
        if (missingOrWrong is not null)
        {
            approvalValues[missingOrWrong] = "false";
        }
        var approvals = new ConfigurationBuilder().AddInMemoryCollection(
            approvalValues.Select(entry => KeyValuePair.Create($"TenantDeployment:Approvals:{Hostname}:{entry.Key}", entry.Value))).Build();
        var command = new TenantDomainDeploymentCommand(store, settings, new DeploymentPathBase(settings));
        var console = new DeploymentOperatorConsole("InsuranceClaims_Test", "activate", Hostname.ToUpperInvariant(), TenantId.ToString());

        int exit = await command.RunAsync(console, OperatorId, approvals, Cancel);

        Assert.Equal(missingOrWrong is null ? 0 : 2, exit);
        if (missingOrWrong is null)
        {
            Assert.Equal((TenantId, Hostname, Version, ApprovalId, OperatorId), store.Activation);
        }
        else
        {
            Assert.Null(store.Activation);
        }
    }

    [Fact]
    public async Task OperatorWithoutDeploymentAuthorityIsRefusedBeforeAnyPrompt()
    {
        DeploymentStore store = new();
        IConfiguration settings = new ConfigurationBuilder().Build();
        var command = new TenantDomainDeploymentCommand(store, settings, new DeploymentPathBase(settings));
        var console = new DeploymentOperatorConsole();

        Assert.Equal(2, await command.RunAsync(console, null, settings, Cancel));
        Assert.Null(store.Activation);
    }

    private sealed class DeploymentStore : ITenantDomainDeployment
    {
        internal (Guid Tenant, string Hostname, string Version, Guid Approval, string Operator)? Activation { get; private set; }

        public Task<TenantDomainRegistration?> ActivateAsync(Guid tenantId, string hostname, string approvedVersion,
            Guid approvalId, string operatorId, CancellationToken token)
        {
            Activation = (tenantId, hostname, approvedVersion, approvalId, operatorId);
            return Task.FromResult<TenantDomainRegistration?>(new(Guid.NewGuid(), hostname, true, approvedVersion));
        }

        public Task<TenantDomainRegistration?> RegisterAsync(Guid tenantId, string hostname, string operatorId,
            CancellationToken token) => throw new NotSupportedException();

        public Task<TenantDomainRegistration?> InspectAsync(Guid tenantId, string hostname, CancellationToken token) =>
            throw new NotSupportedException();
    }
}

internal sealed class DeploymentOperatorConsole(params string[] answers) : IOperatorConsole
{
    private readonly Queue<string> responses = new(answers);

    public bool IsInteractive => true;
    public string Ask(string prompt) => responses.Dequeue();
    public string AskSecret(string prompt) => throw new NotSupportedException();
    public void WriteLine(string text) { }
}
