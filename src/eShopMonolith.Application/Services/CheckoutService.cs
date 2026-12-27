using System.Diagnostics;
using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Diagnostics;
using eShopMonolith.Application.Helpers;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Messaging;
using eShopMonolith.Application.Requests.Discount;
using eShopMonolith.Application.Requests.Order;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Application.Validations;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Enums;
using eShopMonolith.Domain.ValueObjects;
using FluentValidation;

namespace eShopMonolith.Application.Services;

/// <summary>
/// Stock, order and basket in <b>one transaction</b>: lock the basket's products, <see cref="Order.Place"/>, empty the
/// basket, save; the commit releases the locks. Two buyers of the last unit: the second waits, then gets a clear "out
/// of stock" (ADR 0013).
/// </summary>
internal sealed class CheckoutService(
    IBasketRepository baskets,
    IOrderRepository orders,
    IRepository<Customer> customers,
    IProductPricing pricing,
    OrderEventRecorder events,
    ICustomerDirectory customerDirectory,
    IPaymentGateway payments,
    IUnitOfWork unitOfWork,
    ShopMetrics metrics,
    IValidator<CheckoutRequest> validator) : ICheckoutService
{
    public async Task<Result<Guid>> PlaceOrderAsync(string userId, CheckoutRequest request, CancellationToken cancellationToken = default)
    {
        // In a trace, the use case's SQL queries appear as children of this span.
        using var activity = ShopTelemetry.ActivitySource.StartActivity("Checkout");

        var result = await PlaceAsync(userId, request, activity, cancellationToken);
        if (result.IsSuccess)
        {
            activity?.SetTag(ShopTelemetry.Tags.OrderId, result.Value);
            // An online order is placed when it is paid (PaymentCollector).
            if (request.PaymentMethod == PaymentMethod.OnDelivery)
                metrics.OrderPlaced();
        }
        else
        {
            activity.RecordFailure(result.Error.Code);
        }

        return result;
    }

    // Passed in, not Activity.Current: with nobody listening it is null, and the tags must not land on the request's span.
    private async Task<Result<Guid>> PlaceAsync(string userId, CheckoutRequest request, Activity? activity, CancellationToken cancellationToken)
    {
        if (await validator.CheckAsync(request, cancellationToken) is { } invalid)
            return Result.Failure<Guid>(invalid);
        if (request.PaymentMethod == PaymentMethod.Online && !payments.IsEnabled)
            return Result.Failure<Guid>(PaymentErrors.NotAvailable);

        var address = DomainResult.Try(() => DeliveryAddress.Create(
            request.FullName, request.Street, request.City, request.PostalCode, request.Country, request.Phone));
        if (address.IsFailure)
            return Result.Failure<Guid>(address.Error);

        // An order sends e-mails to the address and takes stock: only from somebody who proved the address is theirs.
        if (!await customerDirectory.IsEmailConfirmedAsync(userId, cancellationToken))
            return Result.Failure<Guid>(OrderErrors.EmailNotConfirmed);

        // The row locks last until the order is saved. Everything is loaded inside: a retry starts from scratch.
        Guid orderId = default;
        var placed = await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var result = await PlaceInTransactionAsync(userId, address.Value, request, activity, ct);
            if (result.IsSuccess)
                orderId = result.Value;

            return result;
        }, isCommitted: ct => orders.ExistsAsync(o => o.Id == orderId, ct), cancellationToken: cancellationToken);

        return placed.IsSuccess ? Result.Success(orderId) : Result.Failure<Guid>(placed.Error);
    }

    private async Task<Result<Guid>> PlaceInTransactionAsync(
        string userId, DeliveryAddress address, CheckoutRequest request, Activity? activity, CancellationToken cancellationToken)
    {
        var customer = await customers.FindAsync(c => c.UserId == userId, cancellationToken);
        if (customer is null)
            return Result.Failure<Guid>(AccountErrors.NotACustomer);

        // Two checkouts at once could both pass this count; the rate limit keeps that to a handful – a brake on abuse,
        // not an accounting invariant.
        var waitingCount = await orders.CountAsync(
            o => o.CustomerId == customer.Id && (o.Status == OrderStatus.Placed || o.Status == OrderStatus.AwaitingPayment), cancellationToken);
        if (waitingCount >= Order.MaxPlacedOrdersPerCustomer)
            return Result.Failure<Guid>(OrderErrors.TooManyPlacedOrders);

        // A parallel checkout, cancel or admin save of these products waits, so the stock read here stays true.
        var basket = await baskets.GetForCheckoutAsync(userId, cancellationToken);
        if (basket is null || basket.IsEmpty)
            return Result.Failure<Guid>(OrderErrors.BasketEmpty);

        if (basket.Items.Any(i => !i.Product.IsActive))
            return Result.Failure<Guid>(OrderErrors.BasketHasProblems);

        // The moment the prices are frozen into the order.
        var prices = await pricing.QuoteAsync(
            basket.Items.Select(i => new ProductPriceInput(i.ProductId, i.Product.CategoryId, i.Product.Price.Value)).ToList(),
            cancellationToken);

        activity?.SetTag(ShopTelemetry.Tags.OrderLines, basket.Items.Count);

        var number = await orders.NextNumberAsync(cancellationToken);
        var lines = basket.Items.Select(i => (i.Product, i.Quantity.Value, prices[i.ProductId])).ToList();

        var placed = DomainResult.Try(() => request.PaymentMethod == PaymentMethod.Online
            ? Order.PlaceForOnlinePayment(number, customer, address, lines, payments.Provider, request.PaymentChannel)
            : Order.Place(number, customer, address, lines));
        if (placed.IsFailure)
            return Result.Failure<Guid>(OrderErrors.CannotPlace(placed.Error.Message));

        orders.Add(placed.Value);
        basket.Clear();
        // "We received your order" waits for the money.
        if (request.PaymentMethod == PaymentMethod.OnDelivery)
            await events.RecordAsync(placed.Value, OrderEventType.Placed, cancellationToken);

        var saved = await unitOfWork.SaveChangesAsync(cancellationToken);
        if (saved.IsFailure)
        {
            // Rare with the lock: a product changed by a path that does not lock it. The row version still protects it.
            return Result.Failure<Guid>(saved.Error == CommonErrors.ConcurrencyConflict
                ? OrderErrors.StockChanged
                : saved.Error);
        }

        return Result.Success(placed.Value.Id);
    }
}
