using InsuranceClaims.Modules.Iam.Contracts;
using InsuranceClaims.Modules.Ntf.Contracts;
using InsuranceClaims.Modules.Ntf.Persistence;
using InsuranceClaims.Modules.Org.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace InsuranceClaims.Modules.Ntf.Notifications;

internal sealed class SmsWorker(IServiceScopeFactory scopes, ISmsGateway gateway, ILogger<SmsWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken token)
    {
        if (!gateway.IsConfigured) return;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(15));
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<SmsDispatch>().RunAsync(token);
            }
            catch (Exception error) when (!token.IsCancellationRequested)
            {
                logger.LogError("SMS batch interrupted ({Kind}); inspect pending and unknown counts", error.GetType().Name);
            }
        } while (await timer.WaitForNextTickAsync(token));
    }
}

internal sealed class SmsDispatch(NtfDbContext database, IEnumerable<IInAppNotificationPolicy> policies,
    IBrokerageActivity owners, IOptionalNotificationPolicy flags, IVerifiedNotificationPhone phones,
    ISmsGateway gateway, TimeProvider clock, ILogger<SmsDispatch> logger)
{
    internal static string? Source(string type) => type switch
    {
        "DocumentRequest.Created" => "DocumentRequest", "Case.Closed" => "Case",
        "ExternalPaymentRecorded" or "ExternalPaymentCorrected" or "ExternalPaymentVoided"
            or "ExternalPaymentHeld" or "ExternalPaymentReported" => "ClaimRequest",
        _ => null,
    };

    internal async Task RunAsync(CancellationToken token)
    {
        // System sweep sees only routing keys. Every claim, recheck and receipt is tenant scoped.
        var keys = await database.Database.SqlQuery<RoutingKey>($"""
            SELECT TOP (25) OwnerTenantId, NotificationId FROM dbo.Ntf_InAppNotification
            WHERE SmsState = 'Pending' ORDER BY CreatedAt, NotificationId
            """).ToListAsync(token);
        foreach (var key in keys)
        {
            await DispatchAsync(key.OwnerTenantId, key.NotificationId, token);
        }
    }

    internal async Task DispatchAsync(Guid tenantId, Guid notificationId, CancellationToken token)
    {
        await using var db = NtfDbContext.ForDelivery(database.Database.GetDbConnection(), tenantId);
        var row = await db.Notifications.AsNoTracking().SingleOrDefaultAsync(
            x => x.NotificationId == notificationId && x.SmsState == "Pending", token);
        if (row == null) return;
        // Commit before any external I/O. Even process loss must not cause a second submission.
        if (await MoveAsync("Pending", "Unknown") != 1) return;
        string state = "Unknown";
        try
        {
            state = await DeliverAsync(db, row, token);
        }
        catch (Exception error) when (!token.IsCancellationRequested)
        {
            logger.LogWarning("SMS outcome unknown ({Kind})", error.GetType().Name);
        }
        if (state != "Unknown") await MoveAsync("Unknown", state);
        logger.LogInformation("Business SMS dispatch recorded {State}", state);
        if (state is "Unknown" or "Failed") logger.LogWarning("SMS outcome {State}", state);

        Task<int> MoveAsync(string before, string after) => db.Notifications
            .Where(x => x.NotificationId == notificationId && x.SmsState == before)
            .ExecuteUpdateAsync(set => set.SetProperty(x => x.SmsState, after)
                .SetProperty(x => x.SmsUpdatedAt, clock.GetUtcNow()), token);
    }

    private async Task<string> DeliverAsync(NtfDbContext db, InAppNotification row, CancellationToken token)
    {
        if (Source(row.EventType) is not string source || !gateway.IsConfigured
            || await owners.ActiveOrganizationAsync(row.OwnerTenantId, token) is not Guid owner
            || !await flags.IsSmsEnabledAsync(owner, token)) return "Suppressed";
        var policy = policies.SingleOrDefault(p => p.EventType == row.EventType);
        if (policy == null) return "Suppressed";
        await using var transaction = await db.Database.BeginTransactionAsync(token);
        var recipients = await policy.ResolveRecipientsAsync(new(row.EventId, row.OwnerTenantId, source, row.SourceId,
            0, row.EventType, row.CreatedAt), transaction.GetDbTransaction(), token);
        if (!recipients.Contains(new(row.OwnerTenantId, row.AccountId, row.MembershipId))
            || await phones.CurrentAsync(row.AccountId, token) is not string phone
            || !NotificationSender.IsMobile(phone) || !await flags.AllowEventAsync(owner, row.CreatedAt, token)) return "Suppressed";
        var message = new SmsMessage(phone, SmsMessage.GenericNotice) { DeliveryId = row.NotificationId };
        await gateway.SendAsync(message, token);
        await transaction.CommitAsync(token);
        return message.Receipt is "Accepted" or "Delivered" or "Failed" ? message.Receipt : "Unknown";
    }

    private sealed class RoutingKey
    {
        public Guid OwnerTenantId { get; set; }
        public Guid NotificationId { get; set; }
    }
}
