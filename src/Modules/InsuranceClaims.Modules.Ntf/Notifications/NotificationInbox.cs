using InsuranceClaims.Modules.Ntf.Contracts;
using InsuranceClaims.Modules.Ntf.Persistence;
using Microsoft.EntityFrameworkCore;

namespace InsuranceClaims.Modules.Ntf.Notifications;

internal sealed class NotificationInbox(NtfDbContext database, IEnumerable<IInAppNotificationPolicy> policies, TimeProvider clock)
{
    private const string Preview = "یک اعلان جدید در حساب کاربری شما ثبت شده است.";

    internal InAppNotificationRecipient? Recipient => database.Recipient;

    internal async Task<InAppNotificationPage> ListAsync(
        InAppNotificationRecipient recipient, int offset, int limit, bool unreadOnly, CancellationToken token)
    {
        var visible = await VisibleAsync(recipient, token);
        if (unreadOnly)
        {
            visible = visible.Where(x => x.ReadAt == null);
        }

        int total = await visible.CountAsync(token);
        var items = await visible.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.NotificationId)
            .Skip(offset).Take(limit)
            .Select(x => new InAppNotificationItem(x.NotificationId, Preview, x.CreatedAt, x.ReadAt)).ToListAsync(token);
        return new(items, offset, limit, total);
    }

    internal async Task<int> UnreadCountAsync(InAppNotificationRecipient recipient, CancellationToken token)
    {
        var visible = await VisibleAsync(recipient, token);
        return await visible.CountAsync(x => x.ReadAt == null, token);
    }

    internal async Task<bool> MarkReadAsync(InAppNotificationRecipient recipient, Guid notificationId, CancellationToken token)
    {
        var visible = await VisibleAsync(recipient, token);
        var ids = visible.Where(x => x.NotificationId == notificationId).Select(x => x.NotificationId);
        var target = database.Notifications.Where(x => ids.Contains(x.NotificationId));
        DateTimeOffset now = clock.GetUtcNow();
        int changed = await target.Where(x => x.ReadAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(x => x.ReadAt, x => now < x.CreatedAt ? x.CreatedAt : now), token);
        return changed == 1 || await target.AnyAsync(token);
    }

    private async Task<IQueryable<InAppNotification>> VisibleAsync(
        InAppNotificationRecipient recipient, CancellationToken token)
    {
        var owned = database.Notifications.AsNoTracking()
            .Where(x => x.OwnerTenantId == recipient.TenantId && x.AccountId == recipient.AccountId
                && x.MembershipId == recipient.MembershipId);
        IQueryable<InAppNotification>? visible = null;
        var present = await owned.Select(x => x.EventType).Distinct().ToArrayAsync(token);
        foreach (var policy in policies.Where(x => present.Contains(x.EventType, StringComparer.Ordinal)))
        {
            Guid[] sources = await policy.VisibleSourceIdsAsync(recipient, token);
            if (sources.Length == 0)
            {
                continue;
            }

            string eventType = policy.EventType;
            var allowed = owned.Where(x => x.EventType == eventType && sources.Contains(x.SourceId));
            visible = visible is null ? allowed : visible.Concat(allowed);
        }

        return visible ?? owned.Where(_ => false);
    }
}
