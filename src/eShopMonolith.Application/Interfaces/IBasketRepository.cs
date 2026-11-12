using eShopMonolith.Domain.Entities;

namespace eShopMonolith.Application.Interfaces;

/// <summary>Baskets loaded <b>with</b> their lines and products – the first real need for <c>Include</c>.</summary>
public interface IBasketRepository : IRepository<Basket>
{
    /// <summary>The customer's basket with its items and their products (tracked), or <c>null</c>.</summary>
    Task<Basket?> GetForCustomerAsync(string userId, CancellationToken cancellationToken = default);
}
