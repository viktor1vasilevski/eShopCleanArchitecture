using eShopMonolith.Domain.Entities;

namespace eShopMonolith.Application.Interfaces;

/// <summary>Outbox messages. Changes are saved by <see cref="IUnitOfWork"/>, together with the order change.</summary>
public interface IOutboxRepository : IRepository<OutboxMessage>
{
    /// <summary>
    /// Claims up to <paramref name="maxCount"/> due messages (<see cref="OutboxMessage.IsDueAt"/>), oldest first, for
    /// <paramref name="lease"/> and returns them tracked, so they can be marked. The claim is written at once, in one
    /// statement: a message another processor holds is skipped (not waited for), so two app instances never get the
    /// same message.
    /// </summary>
    Task<IReadOnlyList<OutboxMessage>> ClaimDueAsync(
        DateTime utcNow, int maxCount, TimeSpan lease, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes at most <paramref name="maxCount"/> finished messages: sent before <paramref name="sentBeforeUtc"/> or
    /// given up before <paramref name="failedBeforeUtc"/>. Messages still waiting to be sent are never deleted.
    /// Returns how many were deleted. Runs at once, not through <see cref="IUnitOfWork"/>.
    /// </summary>
    Task<int> DeleteFinishedAsync(
        DateTime sentBeforeUtc, DateTime failedBeforeUtc, int maxCount, CancellationToken cancellationToken = default);
}
