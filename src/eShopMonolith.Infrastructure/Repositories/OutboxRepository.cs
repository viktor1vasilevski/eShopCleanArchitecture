using eShopMonolith.Application.Interfaces;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Infrastructure.Context;
using Microsoft.EntityFrameworkCore;

namespace eShopMonolith.Infrastructure.Repositories;

/// <summary>The generic repository for outbox messages plus a <b>tracked</b> list of the due ones (to mark them).</summary>
internal sealed class OutboxRepository(AppDbContext db) : Repository<OutboxMessage>(db), IOutboxRepository
{
    public async Task<IReadOnlyList<OutboxMessage>> GetDueAsync(DateTime utcNow, int maxCount, CancellationToken cancellationToken = default) =>
        await Set
            .Where(m => m.SentAtUtc == null && m.FailedAtUtc == null && m.NextAttemptAtUtc <= utcNow)
            .OrderBy(m => m.OccurredAtUtc)
            .ThenBy(m => m.Id)
            .Take(maxCount)
            .ToListAsync(cancellationToken);
}
