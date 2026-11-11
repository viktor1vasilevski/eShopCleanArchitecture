using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Diagnostics;
using eShopMonolith.Application.Helpers;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Messaging;
using eShopMonolith.Application.Requests.Order;
using eShopMonolith.Application.Requests.Shared;
using eShopMonolith.Application.Responses.Order;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Entities;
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

internal sealed class CustomerAdminService(
    ICustomerDirectory directory,
    IRepository<Order> orders,
    IRepository<Review> reviews) : ICustomerAdminService
{
    public Task<PagedResult<CustomerSummaryResponse>> GetPagedAsync(CustomerListRequest request, CancellationToken cancellationToken = default) =>
        directory.GetPagedAsync(request, cancellationToken);

    public async Task<Result<CustomerDetailsResponse>> GetAsync(string userId, CancellationToken cancellationToken = default)
    {
        var customer = await directory.GetAsync(userId, cancellationToken);
        if (customer is null)
            return Result.Failure<CustomerDetailsResponse>(CustomerErrors.NotFound);

        var customerOrders = await orders.GetAsync(
            OrderProjections.Summary,
            filter: o => o.Customer != null && o.Customer.UserId == userId,
            orderBy: OrderProjections.NewestFirst,
            cancellationToken: cancellationToken);

        var customerReviews = await reviews.GetAsync(
            r => new Responses.Review.MyReviewResponse(
                r.Id, r.ProductId, r.Product.Name.Value, r.Rating.Value, r.Title, r.Text, r.Status, r.RejectionReason,
                r.CreatedAtUtc, r.UpdatedAtUtc),
            filter: r => r.Customer.UserId == userId,
            orderBy: q => q.OrderByDescending(r => r.CreatedAtUtc).ThenBy(r => r.Id),
            cancellationToken: cancellationToken);

        return Result.Success(new CustomerDetailsResponse(customer, customerOrders, customerReviews));
    }

    public Task<Result> BlockAsync(string userId, CancellationToken cancellationToken = default) =>
        directory.SetBlockedAsync(userId, blocked: true, cancellationToken);

    public Task<Result> UnblockAsync(string userId, CancellationToken cancellationToken = default) =>
        directory.SetBlockedAsync(userId, blocked: false, cancellationToken);

    public Task<int> CountAsync(CancellationToken cancellationToken = default) => directory.CountAsync(cancellationToken);
}
