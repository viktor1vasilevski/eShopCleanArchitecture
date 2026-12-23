using eShopMonolith.Application.Interfaces;
using eShopMonolith.Domain.Entities;

namespace eShopMonolith.Application.Tests.Fakes;

internal sealed class FakeOutboxRepository : FakeRepository<OutboxMessage>, IOutboxRepository
{
    public (DateTime SentBefore, DateTime FailedBefore)? LastDelete { get; private set; }

    // The database claims in one statement; here the entity's own rule and method do the same in memory.
    public Task<IReadOnlyList<OutboxMessage>> ClaimDueAsync(
        DateTime utcNow, int maxCount, TimeSpan lease, CancellationToken cancellationToken = default)
    {
        var due = Items.Where(m => m.IsDueAt(utcNow)).OrderBy(m => m.OccurredAtUtc).Take(maxCount).ToList();
        foreach (var message in due)
            message.Claim(utcNow, lease);
        return Task.FromResult<IReadOnlyList<OutboxMessage>>(due);
    }

    public List<OutboxMessage> Forgotten { get; } = [];

    public void Forget(OutboxMessage message) => Forgotten.Add(message);

    public Task<int> DeleteFinishedAsync(
        DateTime sentBeforeUtc, DateTime failedBeforeUtc, int maxCount, CancellationToken cancellationToken = default)
    {
        LastDelete = (sentBeforeUtc, failedBeforeUtc);
        var old = Items
            .Where(m => (m.SentAtUtc < sentBeforeUtc) || (m.FailedAtUtc < failedBeforeUtc))
            .Take(maxCount)
            .ToList();
        foreach (var message in old)
            Items.Remove(message);
        return Task.FromResult(old.Count);
    }
}
