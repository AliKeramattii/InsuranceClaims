using InsuranceClaims.Host.Persistence;
using Microsoft.EntityFrameworkCore;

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

/// <param name="Available">False if no publisher is configured; nothing was then read or changed.</param>
/// <param name="Dispatched">Events the publisher accepted.</param>
/// <param name="Unknown">Events whose delivery cannot be told; they are not sent again by themselves.</param>
internal sealed record DispatchResult(bool Available, int Dispatched, int Unknown);

/// <summary>
/// Publishes pending events, each at most once. An event is taken out of Pending in one atomic
/// statement before it is sent, so two dispatchers cannot both send it, and a failure or a crash while
/// sending leaves it Unknown for someone to reconcile (IP-07). Nothing runs this on a schedule yet.
/// </summary>
internal sealed partial class OutboxDispatcher(
    IServiceProvider services,
    IOutboxPublisher publisher,
    TimeProvider clock,
    ILogger<OutboxDispatcher> logger)
{
    private const string Pending = "Pending";
    private const string Unknown = "Unknown";
    private const string Dispatched = "Dispatched";

    internal async Task<DispatchResult> DispatchPendingAsync(int limit, CancellationToken cancellationToken)
    {
        if (!publisher.IsConfigured)
        {
            LogUnconfigured(logger);
            return new(Available: false, 0, 0);
        }

        OperationsDbContext database = services.GetRequiredService<OperationsDbContext>();
        DateTimeOffset now = clock.GetUtcNow();
        List<OutboxEvent> due = await database.OutboxEvents.AsNoTracking()
            .Where(x => x.DispatchState == Pending && (x.NextEligibleAt == null || x.NextEligibleAt <= now))
            .OrderBy(x => x.CreatedAt)
            .ThenBy(x => x.StreamVersion)
            .Take(limit)
            .ToListAsync(cancellationToken);

        int dispatched = 0;
        int unknown = 0;
        foreach (OutboxEvent message in due)
        {
            if (!await MoveAsync(database, message.EventId, Pending, Unknown, cancellationToken))
            {
                continue;
            }

            try
            {
                await publisher.PublishAsync(message, cancellationToken);
            }
            catch (Exception failure) when (failure is not OperationCanceledException)
            {
                LogFailed(logger, message.EventId, failure.GetType().Name);
                unknown++;
                continue;
            }

            await MoveAsync(database, message.EventId, Unknown, Dispatched, cancellationToken);
            dispatched++;
        }

        return new(Available: true, dispatched, unknown);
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
