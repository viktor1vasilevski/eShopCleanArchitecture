namespace eShopMonolith.Infrastructure.Options;

/// <summary>
/// Bound from <c>Outbox</c>: how long finished messages are kept. When messages are sent is decided by the background
/// work (<see cref="BackgroundWorkOptions"/>) – there is no poll interval any more (Phase 18).
/// </summary>
public sealed class OutboxOptions
{
    public const string SectionName = "Outbox";

    /// <summary>How long a sent message (with the customer's e-mail address) is kept before it is deleted.</summary>
    public TimeSpan SentRetention { get; set; } = TimeSpan.FromDays(30);

    /// <summary>How long a given-up message is kept for inspection before it is deleted.</summary>
    public TimeSpan FailedRetention { get; set; } = TimeSpan.FromDays(90);

    /// <summary>How often old finished messages are deleted at most (in a sweep, while the database is awake anyway).</summary>
    public TimeSpan RetentionInterval { get; set; } = TimeSpan.FromHours(1);
}
