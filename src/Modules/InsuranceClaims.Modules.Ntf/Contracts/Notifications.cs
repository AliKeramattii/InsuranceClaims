namespace InsuranceClaims.Modules.Ntf.Contracts;

/// <summary>
/// Delivers one text message through the provider the brokerage platform contracts for. Without a
/// configured provider nothing is sent and nothing pretends to be: callers get
/// <see cref="NotificationOutcome.NotConfigured"/>.
/// </summary>
public interface ISmsGateway
{
    bool IsConfigured { get; }

    Task SendAsync(SmsMessage message, CancellationToken cancellationToken);
}

/// <summary>A class rather than a record, so that formatting it cannot print the number or the text.</summary>
public sealed class SmsMessage(string mobile, string text)
{
    public const string GenericNotice = "اعلان تازه‌ای دارید. لطفاً به سامانه مراجعه کنید.";
    public Guid? DeliveryId { get; internal init; }
    public string? Receipt { get; set; }

    /// <summary>11 ASCII digits starting 09.</summary>
    public string Mobile => mobile;

    public string Text => text;

    public override string ToString() => nameof(SmsMessage);
}

public enum NotificationOutcome
{
    Sent,

    /// <summary>No SMS provider is configured. Nothing was sent.</summary>
    NotConfigured,

    InvalidMobile,

    UnknownTemplate,

    /// <summary>The provider failed. The cause is logged without the number or the text.</summary>
    Failed,
}

public sealed record NotificationResult(NotificationOutcome Outcome)
{
    public bool Succeeded => Outcome == NotificationOutcome.Sent;
}

/// <summary>The codes of the message templates (Notifications/Templates.resx).</summary>
public static class NotificationTemplates
{
    public const string CaseRegistered = "CaseRegistered";
    public const string DocumentsRequested = "DocumentsRequested";
    public const string CaseClosed = "CaseClosed";
}

/// <summary>Renders a template in Persian and sends it by SMS.</summary>
public interface INotificationSender
{
    Task<NotificationResult> SendSmsAsync(
        string mobile, string templateCode, IReadOnlyList<string> values, CancellationToken cancellationToken,
        Guid? organizationId = null);
}

public interface IOptionalNotificationPolicy
{
    Task<bool> AllowEventAsync(Guid organizationId, DateTimeOffset createdAt, CancellationToken token) =>
        Task.FromResult(false);
    Task<bool> IsSmsEnabledAsync(Guid organizationId, CancellationToken token);
}
