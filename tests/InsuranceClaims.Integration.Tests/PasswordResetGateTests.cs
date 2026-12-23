using InsuranceClaims.Host.Bootstrap;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace InsuranceClaims.Integration.Tests;

/// <summary>The refusals of the password reset command that happen before any database is opened.</summary>
public sealed class PasswordResetGateTests
{
    // Never opened.
    private const string Offline = "Server=model-only.invalid;Database=ModelOnly;Integrated Security=True";

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    [InlineData("Test")]
    public async Task OutsideDevelopment_IsRefused_EvenWithWorkingProviders_AndAsksNothing(string environment)
    {
        await using ApiTestHost host = await ApiTestHost.StartAsync(
            new ApiTestHost.Settings(Offline) { Environment = environment, WithProviders = true });
        ResetOperator person = Person();

        PasswordResetResult result = await ResetOperator.RunAsync(host, person);

        Assert.Equal(PasswordResetResult.Refused, result);
        Assert.Empty(person.Asked);
        Assert.Contains(TenantDomainDeploymentCommand.AdministratorGroup, person.Output, StringComparison.Ordinal);
    }

    /// <summary>A deployment administrator passes this gate and is asked to confirm the database next.</summary>
    [Fact]
    public async Task InProduction_ADeploymentAdministrator_MayStart()
    {
        await using ApiTestHost host = await ApiTestHost.StartAsync(
            new ApiTestHost.Settings(Offline) { WithProviders = true });
        ResetOperator person = new("SomeOtherDatabase", "synthetic@example.invalid", () => "000000");

        Assert.Equal(PasswordResetResult.Cancelled, await ResetOperator.RunAsync(host, person, "S-1-5-21-1"));
        Assert.Single(person.Asked);
    }

    [Fact]
    public async Task TheCommandLine_OutsideDevelopment_IsRefused()
    {
        ResetOperator person = Person();

        int exit = await OperatorCommands.RunAsync(
            [OperatorCommands.ResetPasswordVerb, "--environment", "Production"], person);

        Assert.Equal(2, exit);
        Assert.Empty(person.Asked);
    }

    [Fact]
    public async Task RedirectedInput_IsRefused_BeforeAskingAnything()
    {
        await using BootstrapHost host = await BootstrapHost.StartAsync(Offline);
        ResetOperator person = new("ModelOnly", "synthetic@example.invalid", () => "000000") { IsInteractive = false };

        Assert.Equal(PasswordResetResult.Refused, await ResetOperator.RunAsync(host.Api, person));
        Assert.Empty(person.Asked);
    }

    [Fact]
    public async Task WithoutAWayToSendACode_IsRefused()
    {
        await using ApiTestHost host = await ApiTestHost.StartAsync(
            new ApiTestHost.Settings(Offline) { Environment = Environments.Development });
        ResetOperator person = Person();

        Assert.Equal(PasswordResetResult.Refused, await ResetOperator.RunAsync(host, person));
        Assert.Empty(person.Asked);
        Assert.Contains("OTP delivery provider", person.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheWrongDatabaseName_StopsBeforeConnecting()
    {
        await using BootstrapHost host = await BootstrapHost.StartAsync(Offline);
        ResetOperator person = new("SomeOtherDatabase", "synthetic@example.invalid", () => "000000");

        Assert.Equal(PasswordResetResult.Cancelled, await ResetOperator.RunAsync(host.Api, person));
        Assert.Single(person.Asked);
    }

    [Theory]
    [InlineData("Elevenchars", null, "12 to 128")]
    [InlineData("Synthetic-password-1", "Synthetic-password-2", "differ")]
    public async Task AShortOrMistypedPassword_StopsBeforeConnecting_AndIsNotRepeated(
        string password, string? repeated, string reason)
    {
        await using BootstrapHost host = await BootstrapHost.StartAsync(Offline);
        ResetOperator person = new("ModelOnly", "synthetic@example.invalid", () => "000000")
        {
            NewPassword = password,
            Repeated = repeated,
        };

        Assert.Equal(PasswordResetResult.Cancelled, await ResetOperator.RunAsync(host.Api, person));
        Assert.Contains(reason, person.Output, StringComparison.Ordinal);
        Assert.DoesNotContain(password, person.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("Code", person.Asked);
        Assert.Empty(host.DevOutput);
    }

    private static ResetOperator Person() => new("ModelOnly", "synthetic@example.invalid", () => "000000");
}
