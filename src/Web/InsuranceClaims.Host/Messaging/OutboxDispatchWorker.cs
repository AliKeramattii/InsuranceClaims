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
                await using AsyncServiceScope scope = scopes.CreateAsyncScope();
                OutboxDispatcher dispatcher = scope.ServiceProvider.GetRequiredService<OutboxDispatcher>();
                DispatchResult result = await dispatcher.DispatchPendingAsync(BatchSize, stoppingToken);
                if (!result.Available)
                {
                    // Await an explicitly configured publisher and a host restart.
                    return;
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
}
