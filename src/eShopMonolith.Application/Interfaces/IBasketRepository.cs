using eShopMonolith.Domain.Entities;

namespace eShopMonolith.Application.Interfaces;

/// <summary>Baskets loaded <b>with</b> their lines and products – the first real need for <c>Include</c>.</summary>
public interface IBasketRepository : IRepository<Basket>
{
    /// <summary>The customer's basket with its items and their products (tracked), or <c>null</c>.</summary>
    Task<Basket?> GetForCustomerAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Like <see cref="GetForCustomerAsync"/>, for the checkout: the basket's products are <b>locked</b> before they are
    /// read, until the transaction ends. Another stock change of the same products waits for it, so the checkout reads
    /// fresh stock and its save cannot lose a race to someone else's change of those rows.
    /// Only inside <see cref="IUnitOfWork.ExecuteInTransactionAsync"/>; without a transaction it throws.
    /// </summary>
    Task<Basket?> GetForCheckoutAsync(string userId, CancellationToken cancellationToken = default);
}
