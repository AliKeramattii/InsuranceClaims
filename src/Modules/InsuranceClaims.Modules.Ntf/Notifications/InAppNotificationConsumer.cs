using System.Data.Common;
using InsuranceClaims.Modules.Ntf.Contracts;
using InsuranceClaims.Modules.Ntf.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Ntf.Notifications;

internal sealed class InAppNotificationConsumer(IEnumerable<IInAppNotificationPolicy> policies, ISmsGateway sms)
    : IInAppNotificationConsumer
{
    private readonly Dictionary<string, IInAppNotificationPolicy> mappings =
        policies.ToDictionary(policy => policy.EventType, StringComparer.Ordinal);

    public IReadOnlyCollection<string> EventTypes => mappings.Keys;

    public async Task ConsumeAsync(
        InAppNotificationEvent message, DbTransaction transaction, CancellationToken cancellationToken)
    {
        if (message.TenantId == Guid.Empty || !mappings.TryGetValue(message.EventType, out var mapping))
        {
            return;
        }

        var recipients = await mapping.ResolveRecipientsAsync(message, transaction, cancellationToken);
        if (recipients.Count == 0)
        {
            return;
        }

        DbConnection connection = transaction.Connection
            ?? throw new InvalidOperationException("The outbox transaction has ended.");
        await using NtfDbContext database = NtfDbContext.ForDelivery(connection, message.TenantId);
        await database.Database.UseTransactionAsync(transaction, cancellationToken);

        var delivered = await database.Notifications.AsNoTracking().Where(x => x.EventId == message.EventId)
            .Select(x => new InAppNotificationRecipient(x.OwnerTenantId, x.AccountId, x.MembershipId))
            .ToListAsync(cancellationToken);
        var seen = delivered.ToHashSet();
        foreach (var recipient in recipients)
        {
            if (recipient.TenantId != message.TenantId || recipient.AccountId == Guid.Empty
                || recipient.MembershipId == Guid.Empty || !seen.Add(recipient))
            {
                continue;
            }

            database.Notifications.Add(new InAppNotification
            {
                NotificationId = Guid.NewGuid(),
                OwnerTenantId = message.TenantId,
                AccountId = recipient.AccountId,
                MembershipId = recipient.MembershipId,
                EventId = message.EventId,
                EventType = message.EventType,
                SourceId = message.SourceId,
                CreatedAt = message.CreatedAt,
                SmsState = sms.IsConfigured && SmsDispatch.Source(message.EventType) != null ? "Pending" : null,
            });
        }

        await database.SaveChangesAsync(cancellationToken);
    }
}
