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

    /// <summary>Never a waiting message. Runs at once, not through <see cref="IUnitOfWork"/>.</summary>
    Task<int> DeleteFinishedAsync(
        DateTime sentBeforeUtc, DateTime failedBeforeUtc, int maxCount, CancellationToken cancellationToken = default);
}
