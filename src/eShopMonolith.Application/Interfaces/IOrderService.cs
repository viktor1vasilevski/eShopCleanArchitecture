using eShopMonolith.Application.Responses.Order;
using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Interfaces;

/// <summary>The signed-in customer's own orders. Other customers' orders are "not found".</summary>
public interface IOrderService
{
    Task<PagedResult<OrderSummaryResponse>> GetMyOrdersAsync(string userId, int page, CancellationToken cancellationToken = default);

    Task<Result<OrderDetailsResponse>> GetMyOrderAsync(string userId, Guid orderId, CancellationToken cancellationToken = default);

    /// <summary>Cancels a placed order and gives its stock back (one transaction).</summary>
    Task<Result> CancelAsync(string userId, Guid orderId, CancellationToken cancellationToken = default);
}
