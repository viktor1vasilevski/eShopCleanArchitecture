using eShopMonolith.Domain.Entities;

namespace eShopMonolith.Application.Interfaces;

public interface IOutboxRepository : IRepository<OutboxMessage>
{
    /// <summary>
    /// Oldest first, tracked. Written at once in one statement: a message another processor holds is skipped, not
    /// waited for, so two instances never get the same message.
    /// </summary>
    Task<IReadOnlyList<OutboxMessage>> ClaimDueAsync(
        DateTime utcNow, int maxCount, TimeSpan lease, CancellationToken cancellationToken = default);

    /// <summary>
    /// Stops tracking a message whose save failed, or every later save would try it again and fail too. The others stay
    /// tracked: their state still has to be saved.
    /// </summary>
    void Forget(OutboxMessage message);

    /// <summary>Never a waiting message. Runs at once, not through <see cref="IUnitOfWork"/>.</summary>
    Task<int> DeleteFinishedAsync(
        DateTime sentBeforeUtc, DateTime failedBeforeUtc, int maxCount, CancellationToken cancellationToken = default);
}
