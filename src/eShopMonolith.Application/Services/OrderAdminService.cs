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

internal sealed class OrderAdminService(IOrderRepository orders, OrderEventRecorder events, IUnitOfWork unitOfWork, ShopMetrics metrics) : IOrderAdminService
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
        var found = await orders.GetAsync(OrderProjections.Details, filter: o => o.Id == orderId, cancellationToken: cancellationToken);
        return found.Count == 0 ? Result.Failure<OrderDetailsResponse>(OrderErrors.NotFound) : Result.Success(found[0]);
    }

    public Task<Result> ShipAsync(Guid orderId, CancellationToken cancellationToken = default) =>
        ChangeAsync(orderId, withLines: false, o => o.Ship(), OrderEventType.Shipped, cancellationToken);

    // No e-mail for "delivered": the customer is holding the parcel.
    public Task<Result> DeliverAsync(Guid orderId, CancellationToken cancellationToken = default) =>
        ChangeAsync(orderId, withLines: false, o => o.Deliver(), e: null, cancellationToken);

    public Task<Result> CancelAsync(Guid orderId, CancellationToken cancellationToken = default) =>
        ChangeAsync(orderId, withLines: true, o => o.Cancel(), OrderEventType.Cancelled, cancellationToken);

    public Task<int> CountPlacedAsync(CancellationToken cancellationToken = default) =>
        orders.CountAsync(o => o.Status == OrderStatus.Placed, cancellationToken);

    /// <summary>
    /// Loads, changes and saves in one request. The order's row version makes a parallel change (e.g. the customer
    /// cancelling while the admin ships) fail with a concurrency conflict instead of both succeeding.
    /// </summary>
    private async Task<Result> ChangeAsync(
        Guid orderId, bool withLines, Action<Order> change, OrderEventType? e, CancellationToken cancellationToken)
    {
        var order = withLines
            ? await orders.GetWithLinesAsync(orderId, cancellationToken)
            : await orders.GetByIdAsync(orderId, cancellationToken);
        if (order is null)
            return Result.Failure(OrderErrors.NotFound);

        var changed = DomainResult.Try(() => change(order));
        if (changed.IsFailure)
            return changed;

        // The customer's e-mail, saved together with the new status (outbox).
        if (e is { } eventType)
            await events.RecordAsync(order, eventType, cancellationToken);

        var saved = await unitOfWork.SaveChangesAsync(cancellationToken);
        if (saved.IsSuccess)
            metrics.OrderStatusChanged(order.Status, ShopMetrics.ChangedBy.Admin);

        return saved;
    }
}
