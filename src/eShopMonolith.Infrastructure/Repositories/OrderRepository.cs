using System.Globalization;
using System.Linq.Expressions;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Infrastructure.Configurations;
using eShopMonolith.Infrastructure.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace eShopMonolith.Infrastructure.Repositories;

internal sealed class OrderRepository(AppDbContext db, TimeProvider timeProvider) : Repository<Order>(db), IOrderRepository
{
    public Task<Order?> GetForCancelAsync(Guid id, CancellationToken cancellationToken = default) =>
        LockedWithLinesAsync(o => o.Id == id, cancellationToken);

    public Task<Order?> GetForCancelByCustomerAsync(Guid id, string userId, CancellationToken cancellationToken = default) =>
        LockedWithLinesAsync(o => o.Id == id && o.Customer != null && o.Customer.UserId == userId, cancellationToken);

    // Like BasketRepository.GetForCheckoutAsync: the product ids untracked, the locks, then the tracked load.
    private async Task<Order?> LockedWithLinesAsync(Expression<Func<Order, bool>> filter, CancellationToken cancellationToken)
    {
        var productIds = await Set
            .AsNoTracking()
            .Where(filter)
            .SelectMany(o => o.Lines.Select(l => l.ProductId))
            .ToListAsync(cancellationToken);

        await ProductRowLocks.LockAsync(Db, productIds, cancellationToken);

        return await WithLinesAndPayment().FirstOrDefaultAsync(filter, cancellationToken);
    }

    public Task<Order?> GetWithPaymentAsync(Guid id, CancellationToken cancellationToken = default) =>
        Set.Include(o => o.Payment).FirstOrDefaultAsync(o => o.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Order>> GetForCustomerAsync(string userId, CancellationToken cancellationToken = default) =>
        // Inside a serializable transaction this read takes a key-range lock on IX_Orders_CustomerId: no order of this
        // customer can be added until the transaction ends.
        await Set.Where(o => o.Customer != null && o.Customer.UserId == userId).ToListAsync(cancellationToken);

    private IQueryable<Order> WithLinesAndPayment() =>
        Set
            .Include(o => o.Customer)
            .Include(o => o.Payment)
            .Include(o => o.Lines)
            .ThenInclude(l => l.Product);

    public async Task<string> NextNumberAsync(CancellationToken cancellationToken = default)
    {
        // A sequence never hands out the same value twice, even to parallel checkouts. A plain command, because
        // EF's SqlQuery wraps the SQL in a sub-query, where SQL Server does not allow NEXT VALUE FOR.
        await Db.Database.OpenConnectionAsync(cancellationToken);
        int next;
        try
        {
            await using var command = Db.Database.GetDbConnection().CreateCommand();
            command.CommandText = $"SELECT NEXT VALUE FOR [{OrderConfiguration.NumberSequence}]";
            command.Transaction = Db.Database.CurrentTransaction?.GetDbTransaction();
            next = Convert.ToInt32(await command.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture);
        }
        finally
        {
            await Db.Database.CloseConnectionAsync();
        }

        var year = timeProvider.GetUtcNow().Year;
        return string.Create(CultureInfo.InvariantCulture, $"{year}-{next:D6}");
    }
}
