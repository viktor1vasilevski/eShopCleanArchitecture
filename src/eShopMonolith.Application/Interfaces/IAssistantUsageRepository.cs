using eShopMonolith.Domain.Entities;

namespace eShopMonolith.Application.Interfaces;

public interface IAssistantUsageRepository : IRepository<AssistantUsage>
{
    /// <summary>
    /// Tracked, or <c>null</c> before the day's first message. The customer is <b>locked</b> until the transaction ends,
    /// so messages sent at once are counted one after another – also when there is no counter to lock yet. Throws
    /// outside <see cref="IUnitOfWork.ExecuteInTransactionAsync"/>.
    /// </summary>
    Task<AssistantUsage?> GetForCountingAsync(Guid customerId, DateOnly day, CancellationToken cancellationToken = default);
}
