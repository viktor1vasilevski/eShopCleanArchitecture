namespace eShopMonolith.Infrastructure.Options;

/// <summary>
/// Bound from <c>BackgroundWork</c>. How the background work (<c>BackgroundWorkService</c>) decides when to use the
/// database. The serverless database pauses when nobody uses it and is billed while it is awake, so the background
/// work never wakes it just to look (Phase 18).
/// </summary>
public sealed class BackgroundWorkOptions
{
    public const string SectionName = "BackgroundWork";

    /// <summary>
    /// How often a sweep may run at most. A sweep claims outbox messages nobody announced (a lease of a crashed
    /// instance, retries from before a restart) and runs the housekeeping (retention, seeding).
    /// </summary>
    public TimeSpan SweepInterval { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// A sweep runs only if somebody else (a request) used the database within this time: then it is awake anyway.
    /// Shorter than the database's auto-pause delay (60 minutes), so a sweep never keeps it from pausing.
    /// </summary>
    public TimeSpan ActivityWindow { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>How often the background work looks at its own clock and counters. In memory only, no database.</summary>
    public TimeSpan CheckInterval { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// After a failed round with real work (e.g. the database was not reachable), the first wait before the next try. It
    /// doubles with every further failure in a row, up to <see cref="MaxFailureRetryDelay"/> (Phase 23).
    /// </summary>
    public TimeSpan FailureRetryDelay { get; set; } = TimeSpan.FromMinutes(1);

    /// <summary>
    /// The longest wait between two tries of a round that keeps failing: a lasting fault then wakes the database at most
    /// once per this time, instead of every minute.
    /// </summary>
    public TimeSpan MaxFailureRetryDelay { get; set; } = TimeSpan.FromHours(1);
}
