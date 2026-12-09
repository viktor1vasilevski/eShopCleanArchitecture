using eShopMonolith.Domain.Entities;

namespace eShopMonolith.Application.Interfaces;

/// <summary>Orders loaded with their lines and products, plus the readable order number.</summary>
public interface IOrderRepository : IRepository<Order>
{
    /// <summary>
    /// The order with its customer, lines and the lines' products (tracked), or <c>null</c> – for a cancel, which gives
    /// the stock back. The products are <b>locked</b> before they are read, until the transaction ends (like
    /// <see cref="IBasketRepository.GetForCheckoutAsync"/>). Only inside
    /// <see cref="IUnitOfWork.ExecuteInTransactionAsync"/>; without a transaction it throws.
    /// </summary>
    Task<Order?> GetForCancelAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Like <see cref="GetForCancelAsync"/>, but only if the order belongs to the customer with this Identity user id –
    /// the owner is part of the query, so someone else's order is never loaded (nor its products locked). <c>null</c>
    /// otherwise.
    /// </summary>
    Task<Order?> GetForCancelByCustomerAsync(Guid id, string userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Every order of the customer with this Identity user id, tracked (to anonymise them when the account is deleted).
    /// Run inside a serializable transaction, the read locks the key range of the customer's orders.
    /// </summary>
    Task<IReadOnlyList<Order>> GetForCustomerAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>The next readable order number, e.g. "2026-001042" (from a SQL sequence).</summary>
    Task<string> NextNumberAsync(CancellationToken cancellationToken = default);
}
