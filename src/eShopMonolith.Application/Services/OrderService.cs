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

internal sealed class OrderService(
    IOrderRepository orders,
    OrderEventRecorder events,
    PaymentRefunder refunder,
    IUnitOfWork unitOfWork,
    ShopMetrics metrics) : IOrderService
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
        var refund = false;
        // The row locks last until the stock is given back: a checkout of the same product waits instead of failing.
        var saved = await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            // Someone else's order is "not found", exactly like one that does not exist.
            var order = await orders.GetForCancelByCustomerAsync(orderId, userId, ct);
            if (order is null)
                return Result.Failure(OrderErrors.NotFound);

            var cancelled = DomainResult.Try(order.Cancel);
            if (cancelled.IsFailure)
                return cancelled;

            refund = order.Payment?.Status == PaymentStatus.RefundPending;
            await events.RecordAsync(order, OrderEventType.Cancelled, ct);
            return await unitOfWork.SaveChangesAsync(ct);
        }, isCommitted: ct => orders.ExistsAsync(o => o.Id == orderId && o.Status == OrderStatus.Cancelled, ct), cancellationToken: cancellationToken);

        // Only once committed: a metric must not count what was rolled back.
        if (saved.IsFailure)
            return saved;

        metrics.OrderStatusChanged(OrderStatus.Cancelled, OrderChangedBy.Customer);

        // The order is cancelled whatever the provider answers; the background work repeats a refund that failed.
        if (refund)
            await refunder.RefundAsync(orderId, cancellationToken);

        return saved;
    }
}
