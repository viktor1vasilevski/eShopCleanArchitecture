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
    // One statement: choose the due rows and write the lease, so no other processor can choose them in between.
    //   UPDLOCK  – the chosen rows are locked for update while the statement runs;
    //   READPAST – rows another processor has locked right now are skipped, not waited for;
    //   ROWLOCK  – lock rows, not pages, so two processors can claim neighbouring messages at the same time.
    // The WHERE clause is OutboxMessage.IsDueAt in SQL. OUTPUT returns the claimed rows, which EF Core then tracks.
    // The CTE is needed because UPDATE TOP (n) itself has no ORDER BY.
    private const string ClaimSql = """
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

    public Task<int> DeleteFinishedAsync(
        DateTime sentBeforeUtc, DateTime failedBeforeUtc, int maxCount, CancellationToken cancellationToken = default) =>
        // A DELETE straight in the database: the rows are not loaded, and the change tracker is not involved.
        Set
            .Where(m => (m.SentAtUtc != null && m.SentAtUtc < sentBeforeUtc)
                || (m.FailedAtUtc != null && m.FailedAtUtc < failedBeforeUtc))
            .OrderBy(m => m.Id)
            .Take(maxCount)
            .ExecuteDeleteAsync(cancellationToken);
}
