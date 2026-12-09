namespace eShopMonolith.Infrastructure.Options;

/// <summary>Bound from <c>Outbox</c>: how long finished messages are kept.</summary>
public sealed class OutboxOptions
{
    public const string SectionName = "Outbox";

    /// <summary>It holds the customer's e-mail address.</summary>
    public TimeSpan SentRetention { get; set; } = TimeSpan.FromDays(30);

    /// <summary>Kept for inspection.</summary>
    public TimeSpan FailedRetention { get; set; } = TimeSpan.FromDays(90);

    /// <summary>At most this often, in a sweep.</summary>
    public TimeSpan RetentionInterval { get; set; } = TimeSpan.FromHours(1);
}
