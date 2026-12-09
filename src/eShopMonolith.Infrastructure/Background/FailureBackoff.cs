namespace eShopMonolith.Infrastructure.Background;

/// <summary>
/// The wait after a failed round: doubled per failure, up to the maximum; a success resets it. Without it a lasting
/// fault is tried every minute and the serverless database never pauses. Not thread-safe: one loop uses it.
/// </summary>
internal sealed class FailureBackoff(TimeSpan firstDelay, TimeSpan maxDelay)
{
    /// <summary>Failed rounds since the last success.</summary>
    public int ConsecutiveFailures { get; private set; }

    /// <summary><see cref="Delay.JustReachedMax"/> is <c>true</c> once per run of failures.</summary>
    public Delay Failed()
    {
        ConsecutiveFailures++;

        var wait = DelayAfter(ConsecutiveFailures);
        var previous = ConsecutiveFailures == 1 ? TimeSpan.Zero : DelayAfter(ConsecutiveFailures - 1);
        return new Delay(wait, wait >= maxDelay && previous < maxDelay);
    }

    /// <summary>2^(n-1) times the first delay; the exponent is capped, so it stays finite.</summary>
    private TimeSpan DelayAfter(int failures)
    {
        var factor = Math.Pow(2, Math.Min(failures - 1, 30));
        return TimeSpan.FromTicks((long)Math.Min(firstDelay.Ticks * factor, maxDelay.Ticks));
    }

    public void Succeeded() => ConsecutiveFailures = 0;

    public readonly record struct Delay(TimeSpan Wait, bool JustReachedMax);
}
