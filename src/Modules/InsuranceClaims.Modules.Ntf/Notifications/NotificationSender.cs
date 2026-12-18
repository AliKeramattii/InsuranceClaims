using System.Globalization;
using System.Resources;
using InsuranceClaims.Modules.Ntf.Contracts;
using Microsoft.Extensions.Logging;

namespace InsuranceClaims.Modules.Ntf.Notifications;

/// <summary>Stands in until an SMS provider is chosen. Nothing is sent.</summary>
internal sealed class UnconfiguredSmsGateway : ISmsGateway
{
    public bool IsConfigured => false;

    public Task SendAsync(SmsMessage message, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("No SMS provider is configured.");
}

internal sealed class UnconfiguredNotificationPolicy : IOptionalNotificationPolicy
{
    public Task<bool> IsSmsEnabledAsync(Guid organizationId, CancellationToken token) => Task.FromResult(false);
}

internal sealed partial class NotificationSender(ISmsGateway gateway, IOptionalNotificationPolicy policy, ILogger<NotificationSender> log)
    : INotificationSender
{
    private static readonly ResourceManager Templates =
        new("InsuranceClaims.Modules.Ntf.Notifications.Templates", typeof(NotificationSender).Assembly);

    public async Task<NotificationResult> SendSmsAsync(
        string mobile, string templateCode, IReadOnlyList<string> values, CancellationToken cancellationToken,
        Guid? organizationId = null)
    {
        ArgumentNullException.ThrowIfNull(values);
        if (!IsMobile(mobile))
        {
            return new NotificationResult(NotificationOutcome.InvalidMobile);
        }

        string? template = Templates.GetString(templateCode, CultureInfo.InvariantCulture);
        if (template is null)
        {
            return new NotificationResult(NotificationOutcome.UnknownTemplate);
        }

        if (!gateway.IsConfigured)
        {
            LogNotConfigured(log, templateCode);
            return new NotificationResult(NotificationOutcome.NotConfigured);
        }
        if (organizationId is not Guid owner || owner == Guid.Empty
            || !await policy.IsSmsEnabledAsync(owner, cancellationToken))
        {
            return new NotificationResult(NotificationOutcome.NotConfigured);
        }

        try
        {
            string text = string.Format(CultureInfo.InvariantCulture, template, [.. values]);
            await gateway.SendAsync(new SmsMessage(mobile, text), cancellationToken);
            return new NotificationResult(NotificationOutcome.Sent);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            // Only the kind of failure is logged: never the number, the text or the provider's answer.
            LogFailed(log, templateCode, error.GetType().Name);
            return new NotificationResult(NotificationOutcome.Failed);
        }
    }

    internal static bool IsMobile(string? mobile) =>
        mobile is { Length: 11 } && mobile.StartsWith("09", StringComparison.Ordinal) && mobile.All(char.IsAsciiDigit);

    [LoggerMessage(Level = LogLevel.Error, Message = "A {Template} message was not sent: no SMS provider is configured.")]
    private static partial void LogNotConfigured(ILogger logger, string template);

    [LoggerMessage(Level = LogLevel.Error, Message = "A {Template} message was not sent: the provider failed ({FailureType}).")]
    private static partial void LogFailed(ILogger logger, string template, string failureType);
}
