using eShopMonolith.Application.Requests.Order;
using eShopMonolith.Application.Responses.Order;
using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Interfaces;

/// <summary>All orders, for the admin.</summary>
public interface IOrderAdminService
{
    Task<PagedResult<OrderSummaryResponse>> GetPagedAsync(OrderListRequest request, CancellationToken cancellationToken = default);

    Task<Result<OrderDetailsResponse>> GetAsync(Guid orderId, CancellationToken cancellationToken = default);

    Task<Result> ShipAsync(Guid orderId, CancellationToken cancellationToken = default);

    Task<Result> DeliverAsync(Guid orderId, CancellationToken cancellationToken = default);

    /// <summary>Cancels a placed order and gives its stock back (one transaction).</summary>
    Task<Result> CancelAsync(Guid orderId, CancellationToken cancellationToken = default);

    /// <summary>Orders waiting to be shipped.</summary>
    Task<int> CountPlacedAsync(CancellationToken cancellationToken = default);
}
