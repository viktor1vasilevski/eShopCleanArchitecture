using eShopMonolith.Application.Interfaces;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Infrastructure.Context;
using Microsoft.EntityFrameworkCore;

namespace eShopMonolith.Infrastructure.Repositories;

/// <summary>The basket with its lines and their products: the case the generic repository cannot cover.</summary>
internal sealed class BasketRepository(AppDbContext db) : Repository<Basket>(db), IBasketRepository
{
    public Task<Basket?> GetForCustomerAsync(string userId, CancellationToken cancellationToken = default) =>
        Set
            .Include(b => b.Items)
            .ThenInclude(i => i.Product)
            .FirstOrDefaultAsync(b => b.Customer.UserId == userId, cancellationToken);

    public async Task<Basket?> GetForCheckoutAsync(string userId, CancellationToken cancellationToken = default)
    {
        // Which products to lock – read without tracking, so nothing stale stays in the context. Then the locks, and only
        // then the tracked load: its products are read after nobody else can change them any more.
        var productIds = await Set
            .AsNoTracking()
            .Where(b => b.Customer.UserId == userId)
            .SelectMany(b => b.Items.Select(i => i.ProductId))
            .ToListAsync(cancellationToken);

        await ProductRowLocks.LockAsync(Db, productIds, cancellationToken);

        return await GetForCustomerAsync(userId, cancellationToken);
    }
}
