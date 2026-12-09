namespace eShopMonolith.Infrastructure.Options;

/// <summary>Bound from <c>BackgroundWork</c>: when the background work may use the serverless database.</summary>
public sealed class BackgroundWorkOptions
{
    public const string SectionName = "BackgroundWork";

    /// <summary>At most this often: a claim for messages nobody announced, then the housekeeping.</summary>
    public TimeSpan SweepInterval { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// A sweep runs only if a request used the database within this time. Shorter than the auto-pause delay (60 min),
    /// so a sweep never keeps it from pausing.
    /// </summary>
    public TimeSpan ActivityWindow { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>In memory only, no database.</summary>
    public TimeSpan CheckInterval { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>The first wait after a failed round; doubles per failure, up to <see cref="MaxFailureRetryDelay"/>.</summary>
    public TimeSpan FailureRetryDelay { get; set; } = TimeSpan.FromMinutes(1);

    /// <summary>A lasting fault wakes the database at most once per this time.</summary>
    public TimeSpan MaxFailureRetryDelay { get; set; } = TimeSpan.FromHours(1);
}
