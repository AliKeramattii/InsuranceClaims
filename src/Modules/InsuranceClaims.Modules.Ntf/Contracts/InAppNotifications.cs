using System.Data.Common;

namespace InsuranceClaims.Modules.Ntf.Contracts;

/// <summary>A reference to a committed tenant event. No event payload enters the inbox.</summary>
public sealed record InAppNotificationEvent(
    Guid EventId, Guid TenantId, string SourceKind, Guid SourceId, long StreamVersion, string EventType,
    DateTimeOffset CreatedAt);

/// <summary>A brokerage membership or a personal account in a specific brokerage destination.</summary>
public sealed record InAppNotificationRecipient(Guid TenantId, Guid AccountId, Guid? MembershipId);

/// <summary>
/// An approved mapping for one existing event type. The source owner resolves current recipients
/// from authoritative records, and can withdraw visibility independently of inbox history.
/// </summary>
public interface IInAppNotificationPolicy
{
    string EventType { get; }

    /// <summary>Resolves only recipients currently entitled to this event, in its tenant.</summary>
    Task<IReadOnlyCollection<InAppNotificationRecipient>> ResolveRecipientsAsync(
        InAppNotificationEvent message, DbTransaction transaction, CancellationToken cancellationToken);

    /// <summary>Returns sources for which this recipient may currently see previews of this event type.</summary>
    Task<Guid[]> VisibleSourceIdsAsync(InAppNotificationRecipient recipient, CancellationToken cancellationToken);
}

/// <summary>Host port for projections that commit together with the outbox dispatch receipt.</summary>
public interface IInAppNotificationConsumer
{
    IReadOnlyCollection<string> EventTypes { get; }

    Task ConsumeAsync(InAppNotificationEvent message, DbTransaction transaction, CancellationToken cancellationToken);
}

public sealed record InAppNotificationItem(
    Guid NotificationId, string Preview, DateTimeOffset CreatedAt, DateTimeOffset? ReadAt);

public sealed record InAppNotificationPage(
    IReadOnlyList<InAppNotificationItem> Items, int Offset, int Limit, int Total);

public sealed record InAppUnreadCount(int UnreadCount);
