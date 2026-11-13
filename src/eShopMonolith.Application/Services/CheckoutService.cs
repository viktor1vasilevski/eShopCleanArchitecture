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
/// <item>load the basket with its items and their products (tracked);</item>
/// <item><see cref="Order.Place"/> checks every line, freezes names and prices and takes the stock;</item>
/// <item>empty the basket and save once.</item>
/// </list>
/// If two customers buy the last unit at the same time, the product's row version lets only one save succeed;
/// the other gets <see cref="OrderErrors.StockChanged"/> and nothing of their checkout is stored.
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

        var customer = await customers.FindAsync(c => c.UserId == userId, cancellationToken);
        if (customer is null)
            return Result.Failure<Guid>(AccountErrors.NotACustomer);

        // An order sends e-mails to the address and takes stock: only from somebody who proved the address is theirs.
        if (!await customerDirectory.IsEmailConfirmedAsync(userId, cancellationToken))
            return Result.Failure<Guid>(OrderErrors.EmailNotConfirmed);

        // Before the basket and the prices are loaded: a customer at the limit gets the answer cheaply. Two checkouts
        // of the same customer at the same moment could both pass this count; the rate limit on checkout keeps that
        // to a handful – the rule is a brake on abuse, not an accounting invariant.
        var placedCount = await orders.CountAsync(
            o => o.CustomerId == customer.Id && o.Status == OrderStatus.Placed, cancellationToken);
        if (placedCount >= Order.MaxPlacedOrdersPerCustomer)
            return Result.Failure<Guid>(OrderErrors.TooManyPlacedOrders);

        var basket = await baskets.GetForCustomerAsync(userId, cancellationToken);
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
        var placed = DomainResult.Try(() => Order.Place(number, customer, address.Value, lines));
        if (placed.IsFailure)
            return Result.Failure<Guid>(OrderErrors.CannotPlace(placed.Error.Message));

        orders.Add(placed.Value);
        basket.Clear();
        // The "order received" e-mail, saved in the same transaction (outbox).
        await events.RecordAsync(placed.Value, OrderEventType.Placed, cancellationToken);

        var saved = await unitOfWork.SaveChangesAsync(cancellationToken);
        if (saved.IsFailure)
        {
            return Result.Failure<Guid>(saved.Error == CommonErrors.ConcurrencyConflict
                ? OrderErrors.StockChanged
                : saved.Error);
        }

        return Result.Success(placed.Value.Id);
    }
}
