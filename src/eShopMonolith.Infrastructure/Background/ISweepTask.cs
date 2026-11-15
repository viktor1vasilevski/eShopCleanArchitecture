namespace eShopMonolith.Infrastructure.Background;

/// <summary>
/// Housekeeping that is never urgent (deleting old rows, seeding). It runs only in a <b>sweep</b> – when somebody else
/// has just used the database, so it is awake anyway (<see cref="BackgroundWorkService"/>). Each task decides itself
/// whether it is due; it remembers its last successful run only after it succeeded, so a failure is tried again in the
/// next sweep. Registered as singletons; the background work calls them one after another, never in parallel.
/// </summary>
internal interface ISweepTask
{
    /// <summary>A short name for the log.</summary>
    string Name { get; }

    Task RunIfDueAsync(DateTime utcNow, CancellationToken cancellationToken);
}
