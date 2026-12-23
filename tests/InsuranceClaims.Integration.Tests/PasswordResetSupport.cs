using System.Text;
using InsuranceClaims.Host.Bootstrap;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace InsuranceClaims.Integration.Tests;

/// <summary>Types the answers of a password reset, and keeps everything the command wrote.</summary>
internal sealed class ResetOperator(string database, string login, Func<string> code) : IOperatorConsole
{
    private readonly StringBuilder output = new();

    public bool IsInteractive { get; init; } = true;

    public string NewPassword { get; init; } = $"Replaced-{Guid.NewGuid():N}";

    public string Approval { get; init; } = Guid.NewGuid().ToString();

    /// <summary>What is typed the second time; the same unless a test says otherwise.</summary>
    public string? Repeated { get; init; }

    internal List<string> Asked { get; } = [];

    internal string Output => output.ToString();

    public void WriteLine(string text) => output.AppendLine(text);

    public string Ask(string prompt) => Record(prompt) switch
    {
        "Type the database name to continue" => database,
        "Staff login to reset" => login,
        "Owner approval reference (UUID)" => Approval,
        "Code" => code(),
        _ => throw new InvalidOperationException($"Unexpected question: {prompt}"),
    };

    public string AskSecret(string prompt) => Record(prompt) switch
    {
        "New password" => NewPassword,
        "New password again" => Repeated ?? NewPassword,
        _ => throw new InvalidOperationException($"Unexpected secret question: {prompt}"),
    };

    internal static async Task<PasswordResetResult> RunAsync(
        ApiTestHost host, ResetOperator person, string? operatorId = null)
    {
        await using AsyncServiceScope scope = host.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<StaffPasswordResetCommand>()
            .RunAsync(person, TestContext.Current.CancellationToken, operatorId);
    }

    private string Record(string prompt)
    {
        Asked.Add(prompt);
        output.AppendLine(prompt);
        return prompt;
    }
}
