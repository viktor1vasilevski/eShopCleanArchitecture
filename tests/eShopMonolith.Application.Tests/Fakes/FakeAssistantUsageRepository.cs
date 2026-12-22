using eShopMonolith.Application.Interfaces;
using eShopMonolith.Domain.Entities;

namespace eShopMonolith.Application.Tests.Fakes;

internal sealed class FakeAssistantUsageRepository : FakeRepository<AssistantUsage>, IAssistantUsageRepository
{
    /// <summary>No locks in memory; but like the real one it refuses to run outside a transaction.</summary>
    public Task<AssistantUsage?> GetForCountingAsync(Guid customerId, DateOnly day, CancellationToken cancellationToken = default)
    {
        FakeUnitOfWork.RequireTransaction();
        return FindAsync(u => u.CustomerId == customerId && u.Day == day, cancellationToken);
    }
}
