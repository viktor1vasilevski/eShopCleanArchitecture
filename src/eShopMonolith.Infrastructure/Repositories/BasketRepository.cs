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
}
