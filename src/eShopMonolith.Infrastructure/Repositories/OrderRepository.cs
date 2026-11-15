using System.Globalization;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Infrastructure.Configurations;
using eShopMonolith.Infrastructure.Context;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace eShopMonolith.Infrastructure.Repositories;

internal sealed class OrderRepository(AppDbContext db, TimeProvider timeProvider) : Repository<Order>(db), IOrderRepository
{
    public Task<Order?> GetWithLinesAsync(Guid id, CancellationToken cancellationToken = default) =>
        WithLines().FirstOrDefaultAsync(o => o.Id == id, cancellationToken);

    public Task<Order?> GetWithLinesForCustomerAsync(Guid id, string userId, CancellationToken cancellationToken = default) =>
        WithLines().FirstOrDefaultAsync(o => o.Id == id && o.Customer != null && o.Customer.UserId == userId, cancellationToken);

    private IQueryable<Order> WithLines() =>
        Set
            .Include(o => o.Customer)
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
