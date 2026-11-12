using eShopMonolith.Application.Interfaces;
using eShopMonolith.Infrastructure.Options;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace eShopMonolith.Infrastructure.Messaging;

/// <summary>
/// Runs inside the web app for its whole lifetime and works through the outbox every few seconds.
/// Each round gets its own DI scope (and so its own DbContext), like a separate request.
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
                await using var scope = scopeFactory.CreateAsyncScope();
                var processor = scope.ServiceProvider.GetRequiredService<IOutboxProcessor>();

                // Keep going while full batches come back (a backlog after an outage), then wait for the timer.
                while (await processor.ProcessDueAsync(stoppingToken) > 0 && !stoppingToken.IsCancellationRequested)
                {
                }

                // Retention: every instance may do it; deleting what is already gone deletes nothing.
                var now = timeProvider.GetUtcNow();
                if (now - lastCleanup >= settings.RetentionInterval)
                {
                    await processor.DeleteFinishedAsync(settings.SentRetention, settings.FailedRetention, stoppingToken);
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
