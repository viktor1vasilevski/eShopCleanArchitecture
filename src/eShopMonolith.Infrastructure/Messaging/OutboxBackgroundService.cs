using eShopMonolith.Application.Interfaces;
using eShopMonolith.Infrastructure.Options;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace eShopMonolith.Infrastructure.Messaging;

/// <summary>
/// Runs inside the web app for its whole lifetime and works through the outbox every few seconds.
/// Each batch gets its own DI scope (and so its own DbContext), like a separate request.
/// An error in one round is logged and the next round tries again: the loop never stops on its own.
/// </summary>
internal sealed partial class OutboxBackgroundService(
    IServiceScopeFactory scopeFactory,
    IOptions<OutboxOptions> options,
    TimeProvider timeProvider,
    ILogger<OutboxBackgroundService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var settings = options.Value;
        using var timer = new PeriodicTimer(settings.PollInterval);
        // MinValue: the first round also cleans up (e.g. after the app slept on F1 for a while).
        var lastCleanup = DateTimeOffset.MinValue;
        do
        {
            try
            {
                // Keep going while messages come back (a backlog after an outage), then wait for the timer. Every batch
                // gets a new scope: a DbContext kept from an earlier batch would hand back its own tracked copy of a
                // message the claim returns again, with the values of back then instead of the database's.
                while (await WithProcessorAsync(p => p.ProcessDueAsync(stoppingToken)) > 0 && !stoppingToken.IsCancellationRequested)
                {
                }

                // Retention: every instance may do it; deleting what is already gone deletes nothing.
                var now = timeProvider.GetUtcNow();
                if (now - lastCleanup >= settings.RetentionInterval)
                {
                    await WithProcessorAsync(p => p.DeleteFinishedAsync(settings.SentRetention, settings.FailedRetention, stoppingToken));
                    lastCleanup = now;
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                // E.g. the database is not reachable for a moment. The messages are safe in the outbox.
                LogRoundFailed(ex);
            }
        }
        while (await WaitAsync(timer, stoppingToken));
    }

    /// <summary>Runs <paramref name="work"/> in its own DI scope (and so its own DbContext), like a separate request.</summary>
    private async Task<int> WithProcessorAsync(Func<IOutboxProcessor, Task<int>> work)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        return await work(scope.ServiceProvider.GetRequiredService<IOutboxProcessor>());
    }

    private static async Task<bool> WaitAsync(PeriodicTimer timer, CancellationToken stoppingToken)
    {
        try
        {
            return await timer.WaitForNextTickAsync(stoppingToken);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Processing the outbox failed; trying again in the next round.")]
    private partial void LogRoundFailed(Exception exception);
}
