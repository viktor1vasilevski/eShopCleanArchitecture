namespace eShopMonolith.Infrastructure.Background;

/// <summary>
/// How long the background work waits after a failed round before it tries again (Phase 23): the first wait, doubled
/// after every further failure in a row, never longer than the maximum; a success starts again from the first wait.
/// <para>
/// Without it a lasting fault (a claim that no longer fits the schema, a permission taken from the app's SQL user) was
/// tried every minute, forever – and every try opens a connection, so the serverless database never paused.
/// </para>
/// Not thread-safe: used by the one background loop only.
/// </summary>
internal sealed class FailureBackoff(TimeSpan firstDelay, TimeSpan maxDelay)
{
    /// <summary>Failed rounds since the last success.</summary>
    public int ConsecutiveFailures { get; private set; }

    /// <summary>
    /// Records one more failure and returns the wait before the next try. <see cref="Delay.JustReachedMax"/> is
    /// <c>true</c> exactly once per run of failures: the first time the wait is the maximum.
    /// </summary>
    public Delay Failed()
    {
        ConsecutiveFailures++;

        var wait = DelayAfter(ConsecutiveFailures);
        var previous = ConsecutiveFailures == 1 ? TimeSpan.Zero : DelayAfter(ConsecutiveFailures - 1);
        return new Delay(wait, wait >= maxDelay && previous < maxDelay);
    }

    /// <summary>2^(n-1) times the first delay, at most the maximum (the exponent is capped, so it stays finite).</summary>
    private TimeSpan DelayAfter(int failures)
    {
        var factor = Math.Pow(2, Math.Min(failures - 1, 30));
        return TimeSpan.FromTicks((long)Math.Min(firstDelay.Ticks * factor, maxDelay.Ticks));
    }

    /// <summary>A round succeeded: the next failure waits the first delay again.</summary>
    public void Succeeded() => ConsecutiveFailures = 0;

    public readonly record struct Delay(TimeSpan Wait, bool JustReachedMax);
}
