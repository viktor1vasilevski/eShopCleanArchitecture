using System.Collections.Concurrent;
using System.Diagnostics;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Messaging;
using eShopMonolith.Infrastructure.Background;
using eShopMonolith.Infrastructure.Messaging;
using eShopMonolith.Infrastructure.Options;
using eShopMonolith.IntegrationTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace eShopMonolith.IntegrationTests;

/// <summary>
/// Phase 23: a background round that keeps failing is tried later and later, so a lasting fault cannot keep the
/// serverless database awake. No database and no web app here: the background service runs on its own, with an outbox
/// processor that fails on purpose and milliseconds instead of minutes.
/// <para>
/// The exact sequence is proven without a clock (the first two tests). The runs with the real clock assert only what a
/// slow, busy build agent cannot break: a stall makes waits longer, never shorter, so the bounds are one-sided. They run
/// in their own collection, after the parallel tests, so the web apps starting next to them do not steal their threads.
/// </para>
/// </summary>
[Collection(RealClockCollection.Name)]
public sealed class BackgroundFailureBackoffTests
{
    [Fact]
    public void The_wait_doubles_up_to_the_maximum_and_starts_again_after_a_success()
    {
        var backoff = new FailureBackoff(TimeSpan.FromMinutes(1), TimeSpan.FromHours(1));

        var delays = Enumerable.Range(0, 8).Select(_ => backoff.Failed()).ToList();

        Assert.Equal([1, 2, 4, 8, 16, 32, 60, 60], delays.Select(d => d.Wait.TotalMinutes));
        // The Error is logged once per run of failures: the first time the wait is the maximum.
        Assert.Equal([false, false, false, false, false, false, true, false], delays.Select(d => d.JustReachedMax));

        backoff.Succeeded();
        Assert.Equal(TimeSpan.FromMinutes(1), backoff.Failed().Wait);
    }

    [Fact]
    public void Hundreds_of_failures_stay_at_the_maximum()
    {
        var backoff = new FailureBackoff(TimeSpan.FromMinutes(1), TimeSpan.FromHours(1));

        // A plain loop: LINQ's Last() over Range().Select() would call the selector for the last element only.
        FailureBackoff.Delay last = default;
        for (var i = 0; i < 500; i++)
            last = backoff.Failed();

        Assert.Equal(500, backoff.ConsecutiveFailures);
        Assert.Equal(TimeSpan.FromHours(1), last.Wait);
    }

    [Fact]
    public async Task A_round_that_keeps_failing_is_tried_later_and_later_and_logs_one_error()
    {
        // 100 ms doubling up to 800 ms: tries at about 0, 0.1, 0.3, 0.7, 1.5, 2.3, 3.1 s. Without the back-off (a try
        // every 100 ms) there would be about 35 in the same time.
        var processor = new FailingProcessor();
        await using var run = await BackgroundRun.StartAsync(processor, first: TimeSpan.FromMilliseconds(100), max: TimeSpan.FromMilliseconds(800));

        run.Signal.Notify();
        await Task.Delay(TimeSpan.FromSeconds(3.5));

        var tries = processor.Tries;
        // At most ~7 on time; a stalled agent only makes it fewer. Far below the ~35 without a back-off.
        Assert.InRange(tries.Count, 3, 10);
        // The back-off reached its maximum: the last wait is close to 800 ms (100 ms without a back-off).
        var lastWait = tries[^1] - tries[^2];
        Assert.True(lastWait >= TimeSpan.FromMilliseconds(650), $"The last wait was {lastWait.TotalMilliseconds} ms.");
        Assert.Single(run.Logs.Entries, e => e.Level == LogLevel.Error);
    }

    [Fact]
    public async Task After_a_success_the_next_failure_waits_the_first_delay_again()
    {
        // Fails 4 times (then waits 100, 200, 400, 800 ms), succeeds on try 5; a new signal then fails again.
        var processor = new FailingProcessor(succeedOnTry: 5);
        await using var run = await BackgroundRun.StartAsync(processor, first: TimeSpan.FromMilliseconds(100), max: TimeSpan.FromSeconds(10));

        run.Signal.Notify();
        await WaitUntilAsync(() => processor.Tries.Count >= 5);
        run.Signal.Notify();
        await WaitUntilAsync(() => processor.Tries.Count >= 7);

        // Try 6 failed after the success: try 7 comes after the first delay (100 ms). Without the reset it would be the
        // fifth failure in a row and wait 1,600 ms.
        var tries = processor.Tries;
        Assert.True(tries[6] - tries[5] < TimeSpan.FromMilliseconds(1200), $"Waited {(tries[6] - tries[5]).TotalMilliseconds} ms.");
    }

    [Fact]
    public async Task A_new_signal_during_the_back_off_is_tried_at_once()
    {
        // The first failure waits 5 s; an order placed meanwhile (a signal) must not wait for that.
        var processor = new FailingProcessor();
        await using var run = await BackgroundRun.StartAsync(processor, first: TimeSpan.FromSeconds(5), max: TimeSpan.FromSeconds(10));

        run.Signal.Notify();
        await WaitUntilAsync(() => processor.Tries.Count >= 1);
        run.Signal.Notify();
        await WaitUntilAsync(() => processor.Tries.Count >= 2);

        var tries = processor.Tries;
        Assert.True(tries[1] - tries[0] < TimeSpan.FromSeconds(2), $"Waited {(tries[1] - tries[0]).TotalMilliseconds} ms.");
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
                throw new TimeoutException("The background work did not try as expected.");
            await Task.Delay(20);
        }
    }

    /// <summary>Throws on every try except <c>succeedOnTry</c> (1-based); records when each try came.</summary>
    private sealed class FailingProcessor(int? succeedOnTry = null) : IOutboxProcessor
    {
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly ConcurrentQueue<TimeSpan> _tries = new();

        public IReadOnlyList<TimeSpan> Tries => [.. _tries];

        public Task<OutboxRound> ProcessDueAsync(CancellationToken cancellationToken = default)
        {
            _tries.Enqueue(_clock.Elapsed);
            return _tries.Count == succeedOnTry
                ? Task.FromResult(OutboxRound.Empty)
                : throw new InvalidOperationException("The claim does not fit the schema (simulated).");
        }

        public Task<int> DeleteFinishedAsync(TimeSpan sentRetention, TimeSpan failedRetention, CancellationToken cancellationToken = default) =>
            Task.FromResult(0);
    }

    /// <summary>The background service alone: real clock, no sweeps, the given processor.</summary>
    private sealed class BackgroundRun : IAsyncDisposable
    {
        private readonly ServiceProvider _services;
        private readonly BackgroundWorkService _service;

        private BackgroundRun(ServiceProvider services, BackgroundWorkService service, OutboxSignal signal, CapturingLoggerProvider logs)
        {
            _services = services;
            _service = service;
            Signal = signal;
            Logs = logs;
        }

        public OutboxSignal Signal { get; }

        public CapturingLoggerProvider Logs { get; }

        public static async Task<BackgroundRun> StartAsync(IOutboxProcessor processor, TimeSpan first, TimeSpan max)
        {
            var logs = new CapturingLoggerProvider();
            var services = new ServiceCollection()
                .AddMetrics()
                .AddLogging(logging => logging.AddProvider(logs))
                .AddSingleton(TimeProvider.System)
                .AddSingleton<DatabaseActivity>()
                .AddScoped(_ => processor)
                .BuildServiceProvider();

            var signal = new OutboxSignal();
            var options = Options.Create(new BackgroundWorkOptions
            {
                CheckInterval = TimeSpan.FromMilliseconds(20),
                // Nobody uses the database here, so no sweep ever runs; only signals and retries.
                SweepInterval = TimeSpan.FromHours(1),
                ActivityWindow = TimeSpan.FromHours(1),
                FailureRetryDelay = first,
                MaxFailureRetryDelay = max,
            });
            var service = new BackgroundWorkService(
                services.GetRequiredService<IServiceScopeFactory>(),
                signal,
                services.GetRequiredService<DatabaseActivity>(),
                [],
                options,
                TimeProvider.System,
                services.GetRequiredService<ILogger<BackgroundWorkService>>());

            await service.StartAsync(CancellationToken.None);
            return new BackgroundRun(services, service, signal, logs);
        }

        public async ValueTask DisposeAsync()
        {
            await _service.StopAsync(CancellationToken.None);
            _service.Dispose();
            await _services.DisposeAsync();
        }
    }
}
