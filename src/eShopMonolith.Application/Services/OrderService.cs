using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Diagnostics;
using eShopMonolith.Application.Helpers;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Messaging;
using eShopMonolith.Application.Requests.Shared;
using eShopMonolith.Application.Responses.Order;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Enums;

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
        var order = await orders.FirstOrDefaultAsync(
            OrderProjections.Details,
            filter: o => o.Id == orderId && o.Customer != null && o.Customer.UserId == userId,
            cancellationToken);
        return order is null ? Result.Failure<OrderDetailsResponse>(OrderErrors.NotFound) : Result.Success(order);
    }

    public async Task<Result> CancelAsync(string userId, Guid orderId, CancellationToken cancellationToken = default)
    {
        // One transaction: the products' row locks (GetForCancelByCustomerAsync) last until the stock is given back, so
        // a checkout of the same product at that moment waits instead of making this save fail (Phase 29).
        var saved = await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            // The owner is part of the query, as in every read: someone else's order is never loaded, and is "not found"
            // exactly like an order that does not exist.
            var order = await orders.GetForCancelByCustomerAsync(orderId, userId, ct);
            if (order is null)
                return Result.Failure(OrderErrors.NotFound);

            // Cancel gives the stock back through the lines' products – saved together with the new status.
            var cancelled = DomainResult.Try(order.Cancel);
            if (cancelled.IsFailure)
                return cancelled;

            await events.RecordAsync(order, OrderEventType.Cancelled, ct);
            return await unitOfWork.SaveChangesAsync(ct);
        }, cancellationToken: cancellationToken);

        // Counted only once it is really saved: a metric must not count what was rolled back.
        if (saved.IsSuccess)
            metrics.OrderStatusChanged(OrderStatus.Cancelled, OrderChangedBy.Customer);

        return saved;
    }
}
