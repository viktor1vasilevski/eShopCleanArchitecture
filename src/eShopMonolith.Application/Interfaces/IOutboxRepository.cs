using eShopMonolith.Domain.Entities;

namespace eShopMonolith.Application.Interfaces;

/// <summary>Outbox messages. Changes are saved by <see cref="IUnitOfWork"/>, together with the order change.</summary>
public interface IOutboxRepository : IRepository<OutboxMessage>
{
    /// <summary>Unsent, not given-up messages whose next attempt is due, oldest first (tracked, so they can be marked).</summary>
    Task<IReadOnlyList<OutboxMessage>> GetDueAsync(DateTime utcNow, int maxCount, CancellationToken cancellationToken = default);
}
