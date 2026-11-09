using System.Globalization;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Infrastructure.Configurations;
using eShopMonolith.Infrastructure.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace eShopMonolith.Infrastructure.Repositories;

/// <summary>The basket with its lines and their products: the case the generic repository cannot cover.</summary>
internal sealed class BasketRepository(AppDbContext db) : Repository<Basket>(db), IBasketRepository
{
    public Task<Basket?> GetForCustomerAsync(string userId, CancellationToken cancellationToken = default) =>
        Set
            .Include(b => b.Items)
            .ThenInclude(i => i.Product)
            .FirstOrDefaultAsync(b => b.Customer.UserId == userId, cancellationToken);
}

internal sealed class OrderRepository(AppDbContext db, TimeProvider timeProvider) : Repository<Order>(db), IOrderRepository
{
    public Task<Order?> GetWithLinesAsync(Guid id, CancellationToken cancellationToken = default) =>
        Set
            .Include(o => o.Customer)
            .Include(o => o.Lines)
            .ThenInclude(l => l.Product)
            .FirstOrDefaultAsync(o => o.Id == id, cancellationToken);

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
