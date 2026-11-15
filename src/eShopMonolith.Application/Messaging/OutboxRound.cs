namespace eShopMonolith.Application.Messaging;

/// <summary>
/// What one outbox round did. <see cref="NextDueAtUtc"/> is the earliest moment a message of this round is due again:
/// a failed send waiting for its back-off, or a message left claimed until its lease runs out. <c>null</c> = nothing of
/// this round comes back. The background work wakes at that moment instead of asking the database every few seconds.
/// </summary>
public sealed record OutboxRound(int Handled, DateTime? NextDueAtUtc)
{
    public static readonly OutboxRound Empty = new(0, null);
}
