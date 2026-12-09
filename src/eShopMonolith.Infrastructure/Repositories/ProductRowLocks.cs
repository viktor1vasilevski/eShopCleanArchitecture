using eShopMonolith.Infrastructure.Context;
using Microsoft.EntityFrameworkCore;

namespace eShopMonolith.Infrastructure.Repositories;

/// <summary>
/// The short pessimistic lock of every stock change (Phase 29, ADR 0013): checkout and cancel lock the products they
/// will change <b>before</b> they read them, and hold the locks until their transaction ends.
/// <list type="bullet">
/// <item><c>UPDLOCK</c> – an update lock: other readers still read, but a second stock change (or any other write of the
/// row) waits until this transaction ends. It then reads the fresh stock instead of failing on the row version.</item>
/// <item><c>ROWLOCK</c> – exactly this row, not its page, so other products stay free.</item>
/// <item>One statement per product, always in the <b>same order</b> (by id): two stock changes with overlapping products
/// queue instead of deadlocking. If SQL Server still chooses a deadlock victim (error 1205), the retrying execution
/// strategy runs the whole use case again.</item>
/// </list>
/// A lock outside a transaction would end with its own statement and protect nothing, so that is an error.
/// </summary>
internal static class ProductRowLocks
{
    public static async Task LockAsync(AppDbContext db, IEnumerable<Guid> productIds, CancellationToken cancellationToken)
    {
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException(
                "A row lock lasts only until its transaction ends: lock the products inside IUnitOfWork.ExecuteInTransactionAsync.");
        }

        // At most 20 (Basket.MaxLines): one index seek each, in a fixed order.
        foreach (var productId in productIds.Distinct().Order())
        {
            await db.Database
                .SqlQuery<Guid>($"SELECT [Id] AS [Value] FROM [Products] WITH (UPDLOCK, ROWLOCK) WHERE [Id] = {productId}")
                .ToListAsync(cancellationToken);
        }
    }
}
