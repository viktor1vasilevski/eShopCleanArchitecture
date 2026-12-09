using eShopMonolith.Infrastructure.Context;
using Microsoft.EntityFrameworkCore;

namespace eShopMonolith.Infrastructure.Repositories;

/// <summary>
/// Locks the products a stock change will touch <b>before</b> reading them, until the transaction ends:
/// <c>UPDLOCK, ROWLOCK</c>, one per product, ordered by id so overlapping changes queue instead of deadlocking
/// (ADR 0013). Outside a transaction a lock would protect nothing, so that is an error.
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
