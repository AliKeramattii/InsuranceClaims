using System.Text;
using InsuranceClaims.Host.Bootstrap;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace InsuranceClaims.Integration.Tests;

/// <summary>
/// The refusals of create-staff-account and grant-member-administration that happen before any
/// database is opened.
/// </summary>
public sealed class MemberCommandGateTests
{
    // Never opened.
    private const string Offline = "Server=model-only.invalid;Database=ModelOnly;Integrated Security=True";

    public static TheoryData<string> Verbs => new()
    {
        OperatorCommands.CreateStaffAccountVerb,
        OperatorCommands.GrantMemberAdministrationVerb,
    };

    public static TheoryData<string, string> VerbsAndEnvironments
    {
        get
        {
            TheoryData<string, string> data = [];
            foreach (string verb in (string[])
                [OperatorCommands.CreateStaffAccountVerb, OperatorCommands.GrantMemberAdministrationVerb])
            {
                foreach (string environment in (string[])["Production", "Staging", "Test"])
                {
                    data.Add(verb, environment);
                }
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(VerbsAndEnvironments))]
    public async Task OutsideDevelopment_IsRefused_EvenWithWorkingProviders_AndAsksNothing(
        string verb, string environment)
    {
        await using ApiTestHost host = await ApiTestHost.StartAsync(
            new ApiTestHost.Settings(Offline) { Environment = environment, WithProviders = true });
        ScriptedConsole person = new([]);

        Assert.True(await RefusedAsync(host, verb, person));
        Assert.Empty(person.Asked);
        Assert.Contains(
            verb == OperatorCommands.CreateStaffAccountVerb ? TenantDomainDeploymentCommand.AdministratorGroup : "only in Development",
            person.Output, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Verbs))]
    public async Task TheCommandLine_OutsideDevelopment_IsRefused(string verb)
    {
        ScriptedConsole person = new([]);

        int exit = await OperatorCommands.RunAsync([verb, "--environment", "Production"], person);

        Assert.Equal(2, exit);
        Assert.Empty(person.Asked);
    }

    [Fact]
    public async Task InProduction_ADeploymentAdministrator_MayStartToCreateAnAccount()
    {
        await using ApiTestHost host = await ApiTestHost.StartAsync(
            new ApiTestHost.Settings(Offline) { WithProviders = true });
        ScriptedConsole person = new(new() { ["Type the database name to continue"] = "SomeOtherDatabase" });
        await using AsyncServiceScope scope = host.Services.CreateAsyncScope();

        StaffAccountResult result = await ActivatorUtilities.CreateInstance<StaffAccountCommand>(scope.ServiceProvider)
            .RunAsync(person, TestContext.Current.CancellationToken, "S-1-5-21-1");

        Assert.Equal(StaffAccountResult.Cancelled, result);
        Assert.Single(person.Asked);
    }

    [Theory]
    [MemberData(nameof(Verbs))]
    public async Task RedirectedInput_IsRefused_BeforeAskingAnything(string verb)
    {
        await using BootstrapHost host = await BootstrapHost.StartAsync(Offline);
        ScriptedConsole person = new([]) { IsInteractive = false };

        Assert.True(await RefusedAsync(host.Api, verb, person));
        Assert.Empty(person.Asked);
    }

    [Theory]
    [MemberData(nameof(Verbs))]
    public async Task TheWrongDatabaseName_StopsBeforeConnecting(string verb)
    {
        await using BootstrapHost host = await BootstrapHost.StartAsync(Offline);
        ScriptedConsole person = new(new() { ["Type the database name to continue"] = "SomeOtherDatabase" });

        Assert.False(await RefusedAsync(host.Api, verb, person));
        Assert.Single(person.Asked);
        Assert.Contains("does not match", person.Output, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CreatingAnAccount_WithoutAWayToSendACode_IsRefused()
    {
        await using ApiTestHost host = await ApiTestHost.StartAsync(
            new ApiTestHost.Settings(Offline) { Environment = Environments.Development });
        ScriptedConsole person = new([]);

        Assert.True(await RefusedAsync(host, OperatorCommands.CreateStaffAccountVerb, person));
        Assert.Empty(person.Asked);
        Assert.Contains("OTP delivery provider", person.Output, StringComparison.Ordinal);
    }

    /// <summary>True for the result Refused; false for Cancelled; anything else fails the test.</summary>
    private static async Task<bool> RefusedAsync(ApiTestHost host, string verb, ScriptedConsole person)
    {
        await using AsyncServiceScope scope = host.Services.CreateAsyncScope();
        CancellationToken cancel = TestContext.Current.CancellationToken;
        if (verb == OperatorCommands.CreateStaffAccountVerb)
        {
            StaffAccountResult created = await ActivatorUtilities
                .CreateInstance<StaffAccountCommand>(scope.ServiceProvider)
                .RunAsync(person, cancel);
            Assert.Contains(created, (StaffAccountResult[])[StaffAccountResult.Refused, StaffAccountResult.Cancelled]);
            return created == StaffAccountResult.Refused;
        }

        MemberAdministrationResult granted = await ActivatorUtilities
            .CreateInstance<MemberAdministrationCommand>(scope.ServiceProvider)
            .RunAsync(person, cancel);
        Assert.Contains(
            granted,
            (MemberAdministrationResult[])[MemberAdministrationResult.Refused, MemberAdministrationResult.Cancelled]);
        return granted == MemberAdministrationResult.Refused;
    }
}

/// <summary>Answers each question by its prompt, and keeps everything the command wrote.</summary>
internal sealed class ScriptedConsole(Dictionary<string, string> answers) : IOperatorConsole
{
    private readonly StringBuilder output = new();

    public bool IsInteractive { get; init; } = true;

    /// <summary>Asked for when the code is wanted, so that it can be read after it was sent.</summary>
    public Func<string>? Code { get; init; }

    internal List<string> Asked { get; } = [];

    internal string Output => output.ToString();

    public void WriteLine(string text) => output.AppendLine(text);

    public string Ask(string prompt) => Answer(prompt);

    public string AskSecret(string prompt) => Answer(prompt);

    private string Answer(string prompt)
    {
        Asked.Add(prompt);
        output.AppendLine(prompt);
        if (prompt == "Code" && Code is not null)
        {
            return Code();
        }

        return answers.TryGetValue(prompt, out string? answer)
            ? answer
            : throw new InvalidOperationException($"Unexpected question: {prompt}");
    }
}
