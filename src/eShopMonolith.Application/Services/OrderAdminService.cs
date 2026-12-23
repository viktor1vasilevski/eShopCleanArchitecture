using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Diagnostics;
using eShopMonolith.Application.Helpers;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Messaging;
using eShopMonolith.Application.Requests.Order;
using eShopMonolith.Application.Responses.Order;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Enums;

namespace eShopMonolith.Application.Services;

internal sealed class OrderAdminService(
    IOrderRepository orders,
    OrderEventRecorder events,
    PaymentRefunder refunder,
    IUnitOfWork unitOfWork,
    ShopMetrics metrics) : IOrderAdminService
{
    public Task<PagedResult<OrderSummaryResponse>> GetPagedAsync(OrderListRequest request, CancellationToken cancellationToken = default)
    {
        var status = request.Status;
        var search = request.Search;
        var from = request.PlacedFromUtc;
        var to = request.PlacedToUtc;
        return orders.GetPagedAsync(
            request,
            OrderProjections.Summary,
            filter: o => (status == null || o.Status == status)
                && (search == null || o.Number.Contains(search) || o.DeliveryAddress.FullName.Contains(search))
                // An order is placed when it is created. From is inclusive, to is exclusive.
                && (from == null || o.CreatedAtUtc >= from)
                && (to == null || o.CreatedAtUtc < to),
            orderBy: OrderProjections.NewestFirst,
            cancellationToken);
    }

    public async Task<Result<OrderDetailsResponse>> GetAsync(Guid orderId, CancellationToken cancellationToken = default)
    {
        var order = await orders.FirstOrDefaultAsync(OrderProjections.Details, filter: o => o.Id == orderId, cancellationToken);
        return order is null ? Result.Failure<OrderDetailsResponse>(OrderErrors.NotFound) : Result.Success(order);
    }

    public async Task<Result> ShipAsync(Guid orderId, CancellationToken cancellationToken = default) =>
        Counted(await ChangeAsync(orderId, orders.GetByIdAsync, o => o.Ship(), OrderEventType.Shipped, cancellationToken), OrderStatus.Shipped);

    // No e-mail for "delivered": the customer is holding the parcel.
    public async Task<Result> DeliverAsync(Guid orderId, CancellationToken cancellationToken = default) =>
        Counted(await ChangeAsync(orderId, orders.GetByIdAsync, o => o.Deliver(), e: null, cancellationToken), OrderStatus.Delivered);

    /// <summary>
    /// One transaction with the products locked until the save: a checkout of the same product waits instead of making
    /// this save fail.
    /// </summary>
    public async Task<Result> CancelAsync(Guid orderId, CancellationToken cancellationToken = default)
    {
        var refund = false;
        var saved = Counted(
            await unitOfWork.ExecuteInTransactionAsync(
                ct => ChangeAsync(
                    orderId, orders.GetForCancelAsync,
                    o =>
                    {
                        o.Cancel();
                        refund = o.Payment?.Status == PaymentStatus.RefundPending;
                    },
                    OrderEventType.Cancelled, ct),
                isCommitted: ct => orders.ExistsAsync(o => o.Id == orderId && o.Status == OrderStatus.Cancelled, ct),
                cancellationToken: cancellationToken),
            OrderStatus.Cancelled);

        // The order is cancelled whatever the provider answers; the background work repeats a refund that failed.
        if (saved.IsSuccess && refund)
            await refunder.RefundAsync(orderId, cancellationToken);

        return saved;
    }

    public Task<int> CountPlacedAsync(CancellationToken cancellationToken = default) =>
        orders.CountAsync(o => o.Status == OrderStatus.Placed, cancellationToken);

    /// <summary>
    /// The row version makes a parallel change (the customer cancelling while the admin ships) a conflict, not two
    /// successes.
    /// </summary>
    private async Task<Result> ChangeAsync(
        Guid orderId, Func<Guid, CancellationToken, Task<Order?>> load, Action<Order> change, OrderEventType? e,
        CancellationToken cancellationToken)
    {
        var order = await load(orderId, cancellationToken);
        if (order is null)
            return Result.Failure(OrderErrors.NotFound);

        var changed = DomainResult.Try(() => change(order));
        if (changed.IsFailure)
            return changed;

        if (e is { } eventType)
            await events.RecordAsync(order, eventType, cancellationToken);

        return await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Only once committed: a metric must not count what was rolled back.</summary>
    private Result Counted(Result saved, OrderStatus status)
    {
        if (saved.IsSuccess)
            metrics.OrderStatusChanged(status, OrderChangedBy.Admin);

        return saved;
    }
}
