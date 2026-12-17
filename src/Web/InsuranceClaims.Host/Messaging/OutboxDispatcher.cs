using InsuranceClaims.Host.Persistence;
using InsuranceClaims.Modules.Ntf.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace InsuranceClaims.Host.Messaging;

/// <summary>Hands one committed event to whatever consumes it outside this transaction.</summary>
internal interface IOutboxPublisher
{
    bool IsConfigured { get; }

    Task PublishAsync(OutboxEvent message, CancellationToken cancellationToken);
}

/// <summary>Stands in until a real provider is chosen. It never reports success.</summary>
internal sealed class UnconfiguredOutboxPublisher : IOutboxPublisher
{
    public bool IsConfigured => false;

    public Task PublishAsync(OutboxEvent message, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("No outbox publisher is configured.");
}

/// <param name="Available">Whether a publisher or internal consumer can accept events.</param>
/// <param name="Dispatched">Events delivered through their selected route.</param>
/// <param name="Unknown">Events whose delivery cannot be told; they are not sent again by themselves.</param>
internal sealed record DispatchResult(bool Available, int Dispatched, int Unknown);

/// <summary>
/// Commits local projections together with their outbox receipt. The separate publisher still
/// claims an event before sending, leaving ambiguous deliveries Unknown for reconciliation (IP-07).
/// </summary>
internal sealed partial class OutboxDispatcher(
    IServiceProvider services,
    IOutboxPublisher publisher,
    IInAppNotificationConsumer inbox,
    TimeProvider clock,
    ILogger<OutboxDispatcher> logger)
{
    private static readonly TimeSpan PublishTimeout = TimeSpan.FromSeconds(15);
    private const string Pending = "Pending";
    private const string Unknown = "Unknown";
    private const string Dispatched = "Dispatched";

    internal bool HasDeliveryRoute => publisher.IsConfigured || inbox.EventTypes.Count != 0;

    internal async Task<DispatchResult> DispatchPendingAsync(int limit, CancellationToken cancellationToken)
    {
        string[] mappedTypes = [.. inbox.EventTypes];
        if (!publisher.IsConfigured && mappedTypes.Length == 0)
        {
            LogUnconfigured(logger);
            return new(Available: false, 0, 0);
        }

        OperationsDbContext database = services.GetRequiredService<OperationsDbContext>();
        DateTimeOffset now = clock.GetUtcNow();
        var pending = database.OutboxEvents.AsNoTracking()
            .Where(x => x.DispatchState == Pending && (x.NextEligibleAt == null || x.NextEligibleAt <= now));
        if (!publisher.IsConfigured)
        {
            pending = pending.Where(x => x.OwnerTenantId != null && x.DeliveryIntentCode == OperationLedger.InternalDelivery
                && mappedTypes.Contains(EF.Functions.Collate(x.EventType, "Latin1_General_100_BIN2")));
        }

        List<OutboxEvent> due = await pending
            .OrderBy(x => x.CreatedAt)
            .ThenBy(x => x.StreamVersion)
            .Take(limit)
            .ToListAsync(cancellationToken);

        int dispatched = 0;
        int unknown = 0;
        foreach (OutboxEvent message in due)
        {
            if (message.OwnerTenantId is Guid tenantId && message.DeliveryIntentCode == OperationLedger.InternalDelivery
                && inbox.EventTypes.Contains(message.EventType, StringComparer.Ordinal))
            {
                if (await DispatchInAppAsync(database, message, tenantId, cancellationToken))
                {
                    dispatched++;
                }
                continue;
            }

            if (!await MoveAsync(database, message.EventId, Pending, Unknown, cancellationToken))
            {
                continue;
            }

            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(PublishTimeout);
                await publisher.PublishAsync(message, timeout.Token);
            }
            catch (Exception failure) when (!cancellationToken.IsCancellationRequested)
            {
                LogFailed(logger, message.EventId, failure.GetType().Name);
                unknown++;
                continue;
            }

            if (await MoveAsync(database, message.EventId, Unknown, Dispatched, cancellationToken))
            {
                dispatched++;
            }
        }

        return new(Available: true, dispatched, unknown);
    }

    private async Task<bool> DispatchInAppAsync(
        OperationsDbContext database, OutboxEvent message, Guid tenantId, CancellationToken token)
    {
        try
        {
            await using var transaction = await database.Database.BeginTransactionAsync(token);
            if (!await MoveAsync(database, message.EventId, Pending, Dispatched, token))
            {
                return false;
            }

            await inbox.ConsumeAsync(new InAppNotificationEvent(message.EventId, tenantId, message.SourceKind,
                message.SourceId, message.StreamVersion, message.EventType, message.CreatedAt),
                transaction.GetDbTransaction(), token);
            await transaction.CommitAsync(token);
            return true;
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            LogFailed(logger, message.EventId, failure.GetType().Name);
            DateTimeOffset retryAt = clock.GetUtcNow().AddSeconds(30);
            await database.OutboxEvents.Where(x => x.EventId == message.EventId && x.DispatchState == Pending)
                .ExecuteUpdateAsync(set => set.SetProperty(x => x.NextEligibleAt, retryAt), token);
            return false;
        }
    }

    private static async Task<bool> MoveAsync(
        OperationsDbContext database, Guid eventId, string from, string to, CancellationToken cancellationToken) =>
        await database.OutboxEvents
            .Where(x => x.EventId == eventId && x.DispatchState == from)
            .ExecuteUpdateAsync(set => set.SetProperty(x => x.DispatchState, to), cancellationToken) == 1;

    [LoggerMessage(Level = LogLevel.Error,
        Message = "No outbox publisher is configured. Events stay pending and nothing is sent.")]
    private static partial void LogUnconfigured(ILogger logger);

    [LoggerMessage(Level = LogLevel.Error, Message = "Publishing outbox event {EventId} failed with {FailureType}.")]
    private static partial void LogFailed(ILogger logger, Guid eventId, string failureType);
}
