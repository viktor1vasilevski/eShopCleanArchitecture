using eShopMonolith.Application.Interfaces;
using eShopMonolith.Domain.Entities;

namespace eShopMonolith.Application.Tests.Fakes;

internal sealed class FakeOutboxRepository : FakeRepository<OutboxMessage>, IOutboxRepository
{
    public Task<IReadOnlyList<OutboxMessage>> GetDueAsync(DateTime utcNow, int maxCount, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<OutboxMessage>>(Items
            .Where(m => m.SentAtUtc == null && m.FailedAtUtc == null && m.NextAttemptAtUtc <= utcNow)
            .OrderBy(m => m.OccurredAtUtc)
            .Take(maxCount)
            .ToList());
}
