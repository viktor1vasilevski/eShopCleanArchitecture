using System.Data;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Infrastructure.Context;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace eShopMonolith.Infrastructure.Repositories;

/// <summary>Claims due messages and deletes old finished ones – two statements EF Core cannot write by itself.</summary>
internal sealed class OutboxRepository(AppDbContext db) : Repository<OutboxMessage>(db), IOutboxRepository
{
    // One statement chooses the due rows and writes the lease. READPAST skips rows another processor holds; ROWLOCK
    // lets two processors claim neighbours. The WHERE is OutboxMessage.IsDueAt; the CTE because UPDATE TOP has no ORDER BY.
    // The level is set first: a pooled connection keeps the one of its last transaction, and READPAST is refused under
    // Serializable (docs/architecture.md, outbox).
    private const string ClaimSql = """
        SET TRANSACTION ISOLATION LEVEL READ COMMITTED;
        WITH due AS (
            SELECT TOP (@maxCount) *
            FROM [OutboxMessages] WITH (UPDLOCK, READPAST, ROWLOCK)
            WHERE [SentAtUtc] IS NULL AND [FailedAtUtc] IS NULL AND [NextAttemptAtUtc] <= @now
              AND ([LockedUntilUtc] IS NULL OR [LockedUntilUtc] < @now)
            ORDER BY [OccurredAtUtc], [Id]
        )
        UPDATE due SET [LockedUntilUtc] = @lockedUntil
        OUTPUT inserted.*
        """;

    public async Task<IReadOnlyList<OutboxMessage>> ClaimDueAsync(
        DateTime utcNow, int maxCount, TimeSpan lease, CancellationToken cancellationToken = default) =>
        // Not composable (an UPDATE), so nothing may be added to this query: EF Core runs it exactly as written.
        await Set
            .FromSqlRaw(ClaimSql,
                new SqlParameter("@maxCount", SqlDbType.Int) { Value = maxCount },
                new SqlParameter("@now", SqlDbType.DateTime2) { Value = utcNow },
                new SqlParameter("@lockedUntil", SqlDbType.DateTime2) { Value = utcNow + lease })
            .ToListAsync(cancellationToken);

    public void Forget(OutboxMessage message) => Db.Entry(message).State = EntityState.Detached;

    public Task<int> DeleteFinishedAsync(
        DateTime sentBeforeUtc, DateTime failedBeforeUtc, int maxCount, CancellationToken cancellationToken = default) =>
        Set
            .Where(m => (m.SentAtUtc != null && m.SentAtUtc < sentBeforeUtc)
                || (m.FailedAtUtc != null && m.FailedAtUtc < failedBeforeUtc))
            .OrderBy(m => m.Id)
            .Take(maxCount)
            .ExecuteDeleteAsync(cancellationToken);
}
