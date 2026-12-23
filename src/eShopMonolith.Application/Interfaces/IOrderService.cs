using eShopMonolith.Application.Responses.Order;
using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Interfaces;

/// <summary>The signed-in customer's own orders. Other customers' orders are "not found".</summary>
public interface IOrderService
{
    Task<PagedResult<OrderSummaryResponse>> GetMyOrdersAsync(string userId, int page, CancellationToken cancellationToken = default);

    Task<Result<OrderDetailsResponse>> GetMyOrderAsync(string userId, Guid orderId, CancellationToken cancellationToken = default);

    /// <summary>Cancels an order that has not shipped and gives its stock back (one transaction), then refunds what was paid.</summary>
    Task<Result> CancelAsync(string userId, Guid orderId, CancellationToken cancellationToken = default);
}
