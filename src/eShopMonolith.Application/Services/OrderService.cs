using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Diagnostics;
using eShopMonolith.Application.Helpers;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Messaging;
using eShopMonolith.Application.Requests.Shared;
using eShopMonolith.Application.Responses.Order;
using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Services;

internal sealed class OrderService(IOrderRepository orders, OrderEventRecorder events, IUnitOfWork unitOfWork, ShopMetrics metrics) : IOrderService
{
    public const int OrdersPerPage = 10;

    public Task<PagedResult<OrderSummaryResponse>> GetMyOrdersAsync(string userId, int page, CancellationToken cancellationToken = default) =>
        orders.GetPagedAsync(
            new PagedRequest { Page = page, PageSize = OrdersPerPage },
            OrderProjections.Summary,
            filter: o => o.Customer != null && o.Customer.UserId == userId,
            orderBy: OrderProjections.NewestFirst,
            cancellationToken);

    public async Task<Result<OrderDetailsResponse>> GetMyOrderAsync(string userId, Guid orderId, CancellationToken cancellationToken = default)
    {
        var found = await orders.GetAsync(
            OrderProjections.Details,
            filter: o => o.Id == orderId && o.Customer != null && o.Customer.UserId == userId,
            cancellationToken: cancellationToken);
        return found.Count == 0 ? Result.Failure<OrderDetailsResponse>(OrderErrors.NotFound) : Result.Success(found[0]);
    }

    public async Task<Result> CancelAsync(string userId, Guid orderId, CancellationToken cancellationToken = default)
    {
        var order = await orders.GetWithLinesAsync(orderId, cancellationToken);
        // Someone else's order is "not found", exactly like an order that does not exist.
        if (order?.Customer is null || order.Customer.UserId != userId)
            return Result.Failure(OrderErrors.NotFound);

        // Cancel gives the stock back through the lines' products – saved together with the new status.
        var cancelled = DomainResult.Try(order.Cancel);
        if (cancelled.IsFailure)
            return cancelled;

        await events.RecordAsync(order, OrderEventType.Cancelled, cancellationToken);
        var saved = await unitOfWork.SaveChangesAsync(cancellationToken);
        // Counted only once it is really saved: a metric must not count what was rolled back.
        if (saved.IsSuccess)
            metrics.OrderStatusChanged(order.Status, ShopMetrics.ChangedBy.Customer);

        return saved;
    }
}
