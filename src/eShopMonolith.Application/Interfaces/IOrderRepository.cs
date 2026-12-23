using eShopMonolith.Domain.Entities;

namespace eShopMonolith.Application.Interfaces;

public interface IOrderRepository : IRepository<Order>
{
    /// <summary>
    /// With customer, payment, lines and products, tracked. The products are <b>locked</b> until the transaction ends, so it
    /// throws outside <see cref="IUnitOfWork.ExecuteInTransactionAsync"/>.
    /// </summary>
    Task<Order?> GetForCancelAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// The owner is part of the query, so someone else's order is never loaded, nor its products locked.
    /// </summary>
    Task<Order?> GetForCancelByCustomerAsync(Guid id, string userId, CancellationToken cancellationToken = default);

    /// <summary>Tracked, without lines: enough for the payment, not for a cancel.</summary>
    Task<Order?> GetWithPaymentAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Tracked. Inside a serializable transaction the read locks the key range of the customer's orders.</summary>
    Task<IReadOnlyList<Order>> GetForCustomerAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>E.g. "2026-001042", from a SQL sequence.</summary>
    Task<string> NextNumberAsync(CancellationToken cancellationToken = default);
}
