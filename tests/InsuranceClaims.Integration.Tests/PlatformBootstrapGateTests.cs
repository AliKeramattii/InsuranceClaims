using InsuranceClaims.Host.Bootstrap;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace InsuranceClaims.Integration.Tests;

/// <summary>The refusals of bootstrap-platform-admin that happen before any database is opened.</summary>
public sealed class PlatformBootstrapGateTests
{
    internal const string Operator = "S-1-5-21-1-2-3-1001";

    // Never opened.
    private const string Offline = "Server=model-only.invalid;Database=ModelOnly;Integrated Security=True";

    /// <summary>Development is no exception: the role reaches every tenant.</summary>
    [Theory]
    [InlineData("Production")]
    [InlineData("Development")]
    public async Task WithoutADeploymentAdministrator_IsRefused_AndAsksNothing(string environment)
    {
        ScriptedConsole person = new([]);

        Assert.Equal(BootstrapResult.Refused, await RunAsync(person, null, environment));
        Assert.Empty(person.Asked);
        Assert.Contains(TenantDomainDeploymentCommand.AdministratorGroup, person.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RedirectedInput_IsRefused_BeforeAskingAnything()
    {
        ScriptedConsole person = new([]) { IsInteractive = false };

        Assert.Equal(BootstrapResult.Refused, await RunAsync(person, Operator));
        Assert.Empty(person.Asked);
    }

    /// <summary>No SMS provider means no second factor, so there is no administrator either.</summary>
    [Fact]
    public async Task WithoutAWayToSendACode_IsRefused()
    {
        ScriptedConsole person = new([]);

        Assert.Equal(BootstrapResult.Refused, await RunAsync(person, Operator, withProviders: false));
        Assert.Empty(person.Asked);
        Assert.Contains("OTP delivery provider", person.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheWrongDatabaseName_StopsBeforeConnecting()
    {
        ScriptedConsole person = new(new() { ["Type the database name to continue"] = "SomeOtherDatabase" });

        Assert.Equal(BootstrapResult.Cancelled, await RunAsync(person, Operator));
        Assert.Single(person.Asked);
    }

    [Theory]
    [InlineData("--password", "synthetic-secret-on-the-command-line")]
    [InlineData("extra", null)]
    public async Task TheCommandLine_TakesNoOtherArgument_AndRepeatsNone(string first, string? second)
    {
        ScriptedConsole person = new([]);
        string[] args = second is null
            ? [OperatorCommands.BootstrapPlatformVerb, first] : [OperatorCommands.BootstrapPlatformVerb, first, second];

        Assert.Equal(2, await OperatorCommands.RunAsync(args, person));
        Assert.Empty(person.Asked);
        Assert.DoesNotContain("synthetic-secret", person.Output, StringComparison.Ordinal);
    }

    private static async Task<BootstrapResult> RunAsync(
        ScriptedConsole person, string? operatorId, string environment = "Production", bool withProviders = true)
    {
        await using ApiTestHost host = await ApiTestHost.StartAsync(
            new ApiTestHost.Settings(Offline) { Environment = environment, WithProviders = withProviders });
        await using AsyncServiceScope scope = host.Services.CreateAsyncScope();
        return await ActivatorUtilities.CreateInstance<PlatformAdminBootstrap>(scope.ServiceProvider)
            .RunAsync(person, operatorId, TestContext.Current.CancellationToken);
    }
}
