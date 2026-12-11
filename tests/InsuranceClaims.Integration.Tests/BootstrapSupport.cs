using System.Text;
using System.Text.RegularExpressions;
using InsuranceClaims.Host.Bootstrap;
using InsuranceClaims.Modules.Iam.Authentication;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace InsuranceClaims.Integration.Tests;

/// <summary>
/// The real Development composition with the Dev providers switched on, whose console the test reads.
/// </summary>
internal sealed class BootstrapHost : IAsyncDisposable
{
    private readonly StringWriter devOutput;

    private BootstrapHost(ApiTestHost api, StringWriter devOutput)
    {
        Api = api;
        this.devOutput = devOutput;
    }

    internal ApiTestHost Api { get; }

    internal string DevOutput => devOutput.ToString();

    /// <summary>The newest code the Dev provider has shown.</summary>
    internal string LatestCode =>
        Regex.Matches(DevOutput, @"\[DEV ONLY\] One-time code: ([0-9]{6})")[^1].Groups[1].Value;

    internal static async Task<BootstrapHost> StartAsync(
        string connectionString, Action<IServiceCollection>? configureServices = null)
    {
        StringWriter devOutput = new();
        ApiTestHost api = await ApiTestHost.StartAsync(new ApiTestHost.Settings(connectionString)
        {
            Environment = Environments.Development,
            UseDevConsoleOtp = true,
            UseDevTestCaptcha = true,
            ConfigureServices = services =>
            {
                services.AddSingleton(new DevConsole(devOutput));
                configureServices?.Invoke(services);
            },
        });
        return new BootstrapHost(api, devOutput);
    }

    internal async Task<BootstrapResult> RunAsync(ScriptedOperator person)
    {
        await using AsyncServiceScope scope = Api.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<FirstAdminBootstrap>()
            .RunAsync(person, TestContext.Current.CancellationToken);
    }

    public ValueTask DisposeAsync() => Api.DisposeAsync();
}

/// <summary>Types the answers a person would, and keeps everything the command wrote.</summary>
internal sealed class ScriptedOperator(string database, Func<string> code) : IOperatorConsole
{
    private readonly StringBuilder output = new();

    public bool IsInteractive { get; init; } = true;

    public string Brokerage { get; } = "Synthetic first brokerage";

    public string Login { get; } = $"first-admin-{Guid.NewGuid():N}@example.invalid";

    public string Password { get; } = $"Synthetic-{Guid.NewGuid():N}";

    /// <summary>A synthetic Iranian mobile, as a person would type it.</summary>
    public string Phone { get; } = $"0900{Random.Shared.Next(1_000_000, 9_999_999)}";

    /// <summary>The number as the product stores it.</summary>
    internal string NormalizedPhone => "+98" + Phone[1..];

    internal List<string> Asked { get; } = [];

    internal string Output => output.ToString();

    public void WriteLine(string text) => output.AppendLine(text);

    public string Ask(string prompt) => Record(prompt) switch
    {
        "Type the database name to continue" => database,
        "Brokerage name" => Brokerage,
        "Administrator login (for example an email address)" => Login,
        "Code" => code(),
        _ => throw new InvalidOperationException($"Unexpected question: {prompt}"),
    };

    public string AskSecret(string prompt) => Record(prompt) switch
    {
        "Password" or "Password again" => Password,
        "Mobile number" => Phone,
        _ => throw new InvalidOperationException($"Unexpected secret question: {prompt}"),
    };

    private string Record(string prompt)
    {
        Asked.Add(prompt);
        output.AppendLine(prompt);
        return prompt;
    }
}
