using InsuranceClaims.Modules.Iam.Contracts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace InsuranceClaims.Modules.Iam.Authentication;

/// <summary>
/// Stand-ins for the SMS and CAPTCHA providers, for a developer's own machine only. Each is off
/// unless switched on, and switching any of them on outside Development stops the application.
/// </summary>
internal static class DevProviders
{
    internal const string ConsoleOtpSetting = "Authentication:UseDevConsoleOtp";
    internal const string TestCaptchaSetting = "Authentication:UseDevTestCaptcha";

    internal static void EnsureAllowed(IConfiguration configuration, IHostEnvironment environment)
    {
        foreach (string setting in (string[])[ConsoleOtpSetting, TestCaptchaSetting, DevelopmentOtpSink.Setting])
        {
            if (IsOn(configuration, setting) && !environment.IsDevelopment())
            {
                throw new InvalidOperationException($"'{setting}' is allowed only in the Development environment.");
            }
        }
    }

    internal static IOtpDelivery ChooseOtpDelivery(
        IConfiguration configuration, IHostEnvironment environment, DevConsole console)
    {
        EnsureAllowed(configuration, environment);
        return IsOn(configuration, ConsoleOtpSetting)
            ? new DevConsoleOtpDelivery(console)
            : DevelopmentOtpSink.Choose(configuration, environment);
    }

    /// <summary>The built-in question, everywhere but where a developer has switched the stand-in on.</summary>
    internal static ICaptchaVerifier ChooseCaptcha(
        IConfiguration configuration, IHostEnvironment environment, TimeProvider clock)
    {
        EnsureAllowed(configuration, environment);
        return IsOn(configuration, TestCaptchaSetting)
            ? new DevTestCaptchaVerifier()
            : new SumCaptcha(clock);
    }

    private static bool IsOn(IConfiguration configuration, string setting) =>
        string.Equals(configuration[setting], "true", StringComparison.OrdinalIgnoreCase);
}

/// <summary>Where the Dev providers write. The process console; a test reads its own.</summary>
internal sealed class DevConsole(TextWriter writer)
{
    private readonly TextWriter writer = TextWriter.Synchronized(writer);

    internal void WriteLine(string line) => writer.WriteLine(line);
}

/// <summary>
/// Development only. Sends no message: it shows the code on the console, never in a log, and shows
/// no phone number. It therefore proves nothing about who holds the phone.
/// </summary>
internal sealed class DevConsoleOtpDelivery(DevConsole console) : IOtpDelivery
{
    public bool IsConfigured => true;

    public Task DeliverAsync(OtpDeliveryRequest request, CancellationToken cancellationToken)
    {
        console.WriteLine($"[DEV ONLY] One-time code: {request.Code}");
        return Task.CompletedTask;
    }
}

/// <summary>Development only. Not a CAPTCHA: it accepts one fixed, public value.</summary>
internal sealed class DevTestCaptchaVerifier : ICaptchaVerifier
{
    internal const string PassingResponse = "dev-captcha-pass";

    public bool IsConfigured => true;

    public Task<bool> VerifyAsync(string response, CancellationToken cancellationToken) =>
        Task.FromResult(string.Equals(response, PassingResponse, StringComparison.Ordinal));
}
