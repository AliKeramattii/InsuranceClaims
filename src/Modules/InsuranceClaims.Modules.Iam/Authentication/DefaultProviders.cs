using System.Collections.Concurrent;
using InsuranceClaims.Modules.Iam.Contracts;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace InsuranceClaims.Modules.Iam.Authentication;

/// <summary>Stands in until an SMS provider is chosen. Sign-in is refused rather than half done.</summary>
internal sealed class UnconfiguredOtpDelivery : IOtpDelivery
{
    public bool IsConfigured => false;

    public Task DeliverAsync(OtpDeliveryRequest request, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("No OTP delivery provider is configured.");
}

/// <summary>Stands in until a CAPTCHA provider is chosen. Nothing passes it.</summary>
internal sealed class UnconfiguredCaptchaVerifier : ICaptchaVerifier
{
    public bool IsConfigured => false;

    public Task<bool> VerifyAsync(string response, CancellationToken cancellationToken) => Task.FromResult(false);
}

/// <summary>
/// For local development only. It sends nothing: the latest code of each phone stays in the memory
/// of this process, where a debugger can read it. It writes the code to no log and no file.
/// </summary>
internal sealed class DevelopmentOtpSink : IOtpDelivery
{
    internal const string Setting = "Authentication:UseDevelopmentOtpSink";

    private readonly ConcurrentDictionary<Guid, string> latest = new();

    public bool IsConfigured => true;

    public Task DeliverAsync(OtpDeliveryRequest request, CancellationToken cancellationToken)
    {
        latest[request.PhoneCredentialId] = request.Code;
        return Task.CompletedTask;
    }

    /// <summary>Takes the code out; it can be read only once.</summary>
    internal bool TryTake(Guid phoneCredentialId, out string? code) => latest.TryRemove(phoneCredentialId, out code);

    /// <summary>Refuses to start if the sink is switched on anywhere but a development environment.</summary>
    internal static IOtpDelivery Choose(IConfiguration configuration, IHostEnvironment environment)
    {
        if (!string.Equals(configuration[Setting], "true", StringComparison.OrdinalIgnoreCase))
        {
            return new UnconfiguredOtpDelivery();
        }

        return environment.IsDevelopment()
            ? new DevelopmentOtpSink()
            : throw new InvalidOperationException(
                $"'{Setting}' is allowed only in the Development environment.");
    }
}
