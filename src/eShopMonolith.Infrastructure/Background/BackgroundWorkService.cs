using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Messaging;
using eShopMonolith.Infrastructure.Messaging;
using eShopMonolith.Infrastructure.Options;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace eShopMonolith.Infrastructure.Background;

/// <summary>
/// Sends the outbox and does the housekeeping, and <b>never wakes the serverless database just to look</b>: it uses it
/// only for <b>a signal</b> (<see cref="OutboxSignal"/>), <b>a known retry</b> (<see cref="OutboxRound.NextDueAtUtc"/>)
/// or <b>a sweep</b> while somebody else keeps the database awake (<see cref="DatabaseActivity"/>). Nothing runs at
/// start-up. Details: <c>docs/architecture.md</c>, outbox.
/// <para>
/// Each round gets its own DI scope: a context kept from an earlier round would hand back its own stale copy of a
/// message the claim returns again.
/// </para>
/// </summary>
internal sealed partial class BackgroundWorkService(
    IServiceScopeFactory scopeFactory,
    OutboxSignal signal,
    DatabaseActivity activity,
    IEnumerable<ISweepTask> sweepTasks,
    IOptions<BackgroundWorkOptions> options,
    TimeProvider timeProvider,
    ILogger<BackgroundWorkService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Its own connections must not count as "in use": each sweep would allow the next, and the database never pause.
        DatabaseActivity.MarkCurrentFlowAsBackground();

        var settings = options.Value;
        var tasks = sweepTasks.ToList();
        DateTime? retryAtUtc = null;
        var lastSweepUtc = DateTime.MinValue;
        var backoff = new FailureBackoff(settings.FailureRetryDelay, settings.MaxFailureRetryDelay);

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                var wait = settings.CheckInterval;
                if (retryAtUtc is { } retryAt && retryAt - UtcNow < wait)
                    wait = retryAt - UtcNow;

                var signalled = await signal.WaitAsync(wait, timeProvider, stoppingToken);

                var now = UtcNow;
                var retryDue = retryAtUtc <= now;
                var sweep = now - lastSweepUtc >= settings.SweepInterval
                    && activity.WasUsedSince(now - settings.ActivityWindow);
                if (!signalled && !retryDue && !sweep)
                    continue;

                try
                {
                    // A retry that is not due yet was not claimed in this round: keep it.
                    var pendingRetry = retryDue ? null : retryAtUtc;
                    retryAtUtc = Earliest(await DrainOutboxAsync(stoppingToken), pendingRetry);
                    backoff.Succeeded();
                }
                catch (Exception ex) when (ex is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
                {
                    // The messages are safe in the outbox. Real work is tried again later and later (FailureBackoff), so
                    // a lasting fault cannot keep the database awake; a sweep waits for the next one.
                    if (signalled || retryDue)
                    {
                        var delay = backoff.Failed();
                        retryAtUtc = now + delay.Wait;
                        if (delay.JustReachedMax)
                            LogRoundKeepsFailing(ex, backoff.ConsecutiveFailures, delay.Wait);
                        else
                            LogRoundFailed(ex);
                    }
                    else
                    {
                        LogRoundFailed(ex);
                    }
                }

                if (sweep)
                {
                    lastSweepUtc = now;
                    await RunSweepTasksAsync(tasks, now, stoppingToken);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    /// <summary>Until a claim finds nothing. Returns when the earliest handled message is due again.</summary>
    private async Task<DateTime?> DrainOutboxAsync(CancellationToken stoppingToken)
    {
        DateTime? next = null;
        OutboxRound round;
        do
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            round = await scope.ServiceProvider.GetRequiredService<IOutboxProcessor>().ProcessDueAsync(stoppingToken);
            next = Earliest(next, round.NextDueAtUtc);
        }
        while (round.Handled > 0 && !stoppingToken.IsCancellationRequested);

        return next;
    }

    private static DateTime? Earliest(DateTime? a, DateTime? b) => a is null ? b : b is null ? a : a < b ? a : b;

    private async Task RunSweepTasksAsync(List<ISweepTask> tasks, DateTime now, CancellationToken stoppingToken)
    {
        foreach (var task in tasks)
        {
            try
            {
                await task.RunIfDueAsync(now, stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
            {
                LogSweepTaskFailed(ex, task.Name);
            }
        }
    }

    private DateTime UtcNow => timeProvider.GetUtcNow().UtcDateTime;

    [LoggerMessage(Level = LogLevel.Warning, Message = "Processing the outbox failed; trying again later.")]
    private partial void LogRoundFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Error,
        Message = "Processing the outbox failed {Failures} times in a row; trying again only every {Delay} until it works.")]
    private partial void LogRoundKeepsFailing(Exception exception, int failures, TimeSpan delay);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Background task \"{Task}\" failed; trying again in the next sweep.")]
    private partial void LogSweepTaskFailed(Exception exception, string task);
}
