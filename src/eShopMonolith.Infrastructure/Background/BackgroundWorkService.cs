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
/// The app's background work: it sends the outbox and does the housekeeping. It is built around one rule – <b>it never
/// wakes the database just to look</b> (Phase 18). The database is serverless: it pauses when nobody uses it and is
/// billed while it is awake, and before this phase a claim every 5 seconds kept it awake as long as the app ran.
/// <para>It waits in memory and uses the database only for:</para>
/// <list type="bullet">
/// <item><b>a signal</b> – a request has just committed an outbox message (<see cref="OutboxSignal"/>): sent at once;</item>
/// <item><b>a known retry</b> – a send of this process failed and its back-off ends now
/// (<see cref="OutboxRound.NextDueAtUtc"/>);</item>
/// <item><b>a sweep</b> – somebody else used the database within <see cref="BackgroundWorkOptions.ActivityWindow"/>
/// (<see cref="DatabaseActivity"/>), at most once per <see cref="BackgroundWorkOptions.SweepInterval"/>: one claim for
/// messages nobody announced (a crashed instance's lease, retries from before a restart, another instance's message),
/// then the <see cref="ISweepTask"/>s (retention, seeding).</item>
/// </list>
/// Nothing runs at start-up: a cold start of the free App Service plan no longer wakes the database.
/// <para>
/// Each outbox round gets its own DI scope (and so its own DbContext), like a separate request: a context kept from an
/// earlier round would hand back its own tracked copy of a message the claim returns again. An error is logged and the
/// loop goes on; it never stops on its own. A round that keeps failing is tried later and later
/// (<see cref="FailureBackoff"/>, Phase 23).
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
        // Every connection opened from here on is the background work's own: it must not count as "the database is in
        // use" – otherwise each sweep would allow the next one and the database would never pause.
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
                    // E.g. the database is not reachable for a moment. The messages are safe in the outbox. Real work (a
                    // signal or a retry) is tried again – soon after a first failure, later and later while it keeps
                    // failing (Phase 23), so a lasting fault cannot keep the database awake. A sweep simply waits for
                    // the next one. A new signal is still tried at once: its request has just woken the database.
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
            // The app is stopping.
        }
    }

    /// <summary>Claims and sends until a claim finds nothing. Returns when the earliest handled message is due again.</summary>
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
