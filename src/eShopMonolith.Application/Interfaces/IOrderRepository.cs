using eShopMonolith.Domain.Entities;

namespace eShopMonolith.Application.Interfaces;

/// <summary>Orders loaded with their lines and products, plus the readable order number.</summary>
public interface IOrderRepository : IRepository<Order>
{
    /// <summary>The order with its customer, lines and the lines' products (tracked), or <c>null</c>.</summary>
    Task<Order?> GetWithLinesAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>The next readable order number, e.g. "2026-001042" (from a SQL sequence).</summary>
    Task<string> NextNumberAsync(CancellationToken cancellationToken = default);
}
