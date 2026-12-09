namespace eShopMonolith.Infrastructure.Background;

/// <summary>
/// Housekeeping that is never urgent, run only in a <b>sweep</b>. Each task decides whether it is due and remembers
/// only a successful run, so a failure is tried again next sweep. Singletons, called one after another.
/// </summary>
internal interface ISweepTask
{
    /// <summary>For the log.</summary>
    string Name { get; }

    Task RunIfDueAsync(DateTime utcNow, CancellationToken cancellationToken);
}
