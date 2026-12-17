namespace InsuranceClaims.Host.Messaging;

/// <summary>Runs committed outbox delivery in separate scopes when the Host has opted in.</summary>
internal sealed partial class OutboxDispatchWorker(
    IServiceScopeFactory scopes, IConfiguration configuration, TimeProvider clock, ILogger<OutboxDispatchWorker> logger)
    : BackgroundService
{
    private const int BatchSize = 100;
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(15);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!configuration.GetValue<bool>("Outbox:DispatchEnabled"))
        {
            return;
        }

        using PeriodicTimer timer = new(Interval, clock);
        do
        {
            try
            {
                long started = clock.GetTimestamp();
                await using AsyncServiceScope scope = scopes.CreateAsyncScope();
                OutboxDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<OutboxDispatcher>();
                DispatchResult result = await dispatcher.DispatchPendingAsync(BatchSize, stoppingToken);
                if (!result.Available)
                {
                    // Await a configured delivery route and a host restart.
                    return;
                }
                if (result.Dispatched > 0 || result.Unknown > 0)
                {
                    LogBatch(logger, result.Dispatched, result.Unknown, clock.GetElapsedTime(started).TotalMilliseconds);
                }
            }
            catch (Exception failure) when (!stoppingToken.IsCancellationRequested)
            {
                LogRunFailed(logger, failure.GetType().Name);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Outbox polling failed with {FailureType}.")]
    private static partial void LogRunFailed(ILogger logger, string failureType);

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Outbox batch recorded {Dispatched} deliveries and {Unknown} unknown outcomes in {ElapsedMilliseconds} ms.")]
    private static partial void LogBatch(ILogger logger, int dispatched, int unknown, double elapsedMilliseconds);
}
