using eShopMonolith.Domain.Entities;

namespace eShopMonolith.Application.Interfaces;

public interface IBasketRepository : IRepository<Basket>
{
    /// <summary>With items and their products, tracked.</summary>
    Task<Basket?> GetForCustomerAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// The products are <b>locked</b> before they are read, until the transaction ends, so the stock read stays true.
    /// Throws outside <see cref="IUnitOfWork.ExecuteInTransactionAsync"/>.
    /// </summary>
    Task<Basket?> GetForCheckoutAsync(string userId, CancellationToken cancellationToken = default);
}
