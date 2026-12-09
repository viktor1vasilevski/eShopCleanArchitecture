namespace eShopMonolith.Application.Messaging;

/// <summary>
/// <see cref="NextDueAtUtc"/>: when a message of this round is due again (back-off or lease end); <c>null</c> = never.
/// The background work wakes then instead of asking the database.
/// </summary>
public sealed record OutboxRound(int Handled, DateTime? NextDueAtUtc)
{
    public static readonly OutboxRound Empty = new(0, null);
}
