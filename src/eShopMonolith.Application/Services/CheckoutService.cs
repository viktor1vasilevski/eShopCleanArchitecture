using System.Diagnostics;
using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Diagnostics;
using eShopMonolith.Application.Helpers;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Messaging;
using eShopMonolith.Application.Requests.Discount;
using eShopMonolith.Application.Requests.Order;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Enums;
using eShopMonolith.Domain.ValueObjects;

namespace eShopMonolith.Application.Services;

/// <summary>
/// Placing an order – the clearest difference to eShopAzure. Stock, order and basket live in one database context,
/// so this is <b>one transaction</b>:
/// <list type="number">
/// <item>lock the basket's products, then load the basket with its items and those products (tracked);</item>
/// <item><see cref="Order.Place"/> checks every line, freezes names and prices and takes the stock;</item>
/// <item>empty the basket and save once; the commit releases the locks.</item>
/// </list>
/// If two customers buy the last unit at the same time, the second one waits for the first one's lock, then reads the
/// empty stock and gets a clear "out of stock" (Phase 29). Before that, the product's row version decided the race – and
/// also failed checkouts that had enough stock, only because someone else had touched the same product row.
/// eShopAzure needed "reserve stock → save the order → give the stock back on failure" across two modules.
/// </summary>
internal sealed class CheckoutService(
    IBasketRepository baskets,
    IOrderRepository orders,
    IRepository<Customer> customers,
    IProductPricing pricing,
    OrderEventRecorder events,
    ICustomerDirectory customerDirectory,
    IUnitOfWork unitOfWork,
    ShopMetrics metrics) : ICheckoutService
{
    public async Task<Result<Guid>> PlaceOrderAsync(string userId, CheckoutRequest request, CancellationToken cancellationToken = default)
    {
        // One span around the whole use case: in a trace, its SQL queries appear as its children.
        using var activity = ShopTelemetry.ActivitySource.StartActivity("Checkout");

        var result = await PlaceAsync(userId, request, activity, cancellationToken);
        if (result.IsSuccess)
        {
            activity?.SetTag(ShopTelemetry.Tags.OrderId, result.Value);
            metrics.OrderPlaced();
        }
        else
        {
            activity.RecordFailure(result.Error.Code);
        }

        return result;
    }

    // The activity is passed in (not Activity.Current): with nobody listening it is null, and the tags must then not
    // land on the HTTP request's span instead.
    private async Task<Result<Guid>> PlaceAsync(string userId, CheckoutRequest request, Activity? activity, CancellationToken cancellationToken)
    {
        var address = DomainResult.Try(() => DeliveryAddress.Create(
            request.FullName, request.Street, request.City, request.PostalCode, request.Country, request.Phone));
        if (address.IsFailure)
            return Result.Failure<Guid>(address.Error);

        // An order sends e-mails to the address and takes stock: only from somebody who proved the address is theirs.
        if (!await customerDirectory.IsEmailConfirmedAsync(userId, cancellationToken))
            return Result.Failure<Guid>(OrderErrors.EmailNotConfirmed);

        // One transaction, so the products' row locks (GetForCheckoutAsync) last until the order is saved. Everything
        // the work tracks is loaded inside it: after a transient error it runs again from the start.
        Guid orderId = default;
        var placed = await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var result = await PlaceInTransactionAsync(userId, address.Value, activity, ct);
            if (result.IsSuccess)
                orderId = result.Value;

            return result;
        }, cancellationToken: cancellationToken);

        return placed.IsSuccess ? Result.Success(orderId) : Result.Failure<Guid>(placed.Error);
    }

    private async Task<Result<Guid>> PlaceInTransactionAsync(
        string userId, DeliveryAddress address, Activity? activity, CancellationToken cancellationToken)
    {
        var customer = await customers.FindAsync(c => c.UserId == userId, cancellationToken);
        if (customer is null)
            return Result.Failure<Guid>(AccountErrors.NotACustomer);

        // Before the basket and the prices are loaded: a customer at the limit gets the answer cheaply. Two checkouts
        // of the same customer at the same moment could both pass this count; the rate limit on checkout keeps that
        // to a handful – the rule is a brake on abuse, not an accounting invariant.
        var placedCount = await orders.CountAsync(
            o => o.CustomerId == customer.Id && o.Status == OrderStatus.Placed, cancellationToken);
        if (placedCount >= Order.MaxPlacedOrdersPerCustomer)
            return Result.Failure<Guid>(OrderErrors.TooManyPlacedOrders);

        // Locks the basket's products first: a parallel checkout, cancel or admin save of one of them waits until this
        // transaction ends, so the stock read here is still true when the order is saved (Phase 29).
        var basket = await baskets.GetForCheckoutAsync(userId, cancellationToken);
        if (basket is null || basket.IsEmpty)
            return Result.Failure<Guid>(OrderErrors.BasketEmpty);

        if (basket.Items.Any(i => !i.Product.IsActive))
            return Result.Failure<Guid>(OrderErrors.BasketHasProblems);

        // The prices with the discounts active right now: this is the moment they are frozen into the order.
        var prices = await pricing.QuoteAsync(
            basket.Items.Select(i => new ProductPriceInput(i.ProductId, i.Product.CategoryId, i.Product.Price.Value)).ToList(),
            cancellationToken);

        activity?.SetTag(ShopTelemetry.Tags.OrderLines, basket.Items.Count);

        var number = await orders.NextNumberAsync(cancellationToken);
        var lines = basket.Items.Select(i => (i.Product, i.Quantity.Value, prices[i.ProductId])).ToList();

        // The domain checks stock and visibility of every line before it changes anything.
        var placed = DomainResult.Try(() => Order.Place(number, customer, address, lines));
        if (placed.IsFailure)
            return Result.Failure<Guid>(OrderErrors.CannotPlace(placed.Error.Message));

        orders.Add(placed.Value);
        basket.Clear();
        // The "order received" e-mail, saved in the same transaction (outbox).
        await events.RecordAsync(placed.Value, OrderEventType.Placed, cancellationToken);

        var saved = await unitOfWork.SaveChangesAsync(cancellationToken);
        if (saved.IsFailure)
        {
            // With the lock a conflict is rare now: a product row changed without the lock (e.g. a basket line added in
            // another tab after the lock was taken). The row version still keeps it from being overwritten.
            return Result.Failure<Guid>(saved.Error == CommonErrors.ConcurrencyConflict
                ? OrderErrors.StockChanged
                : saved.Error);
        }

        return Result.Success(placed.Value.Id);
    }
}
