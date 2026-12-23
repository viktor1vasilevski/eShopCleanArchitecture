using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Entities;

namespace eShopMonolith.Application.Constants;

/// <summary>Errors of the basket and orders. Codes starting with "Basket." send the customer back to the basket.</summary>
public static class OrderErrors
{
    public static readonly Error NotFound = new("Order.NotFound", "The order was not found.");
    public static readonly Error BasketEmpty = new("Basket.Empty", "Your basket is empty.");

    public static readonly Error ProductNotAvailable = new("Basket.ProductNotAvailable", "This product is not available.");

    public static readonly Error BasketHasProblems = new(
        "Basket.HasProblems", "Some products in your basket are no longer available. Check your basket and try again.");

    /// <summary>Another order took the stock between loading the basket and saving the order.</summary>
    public static readonly Error StockChanged = new(
        "Basket.StockChanged", "The stock of a product in your basket changed just now. Check your basket and try again.");

    public static Error NotEnoughStock(string productName, int available) =>
        new("Basket.NotEnoughStock", available == 0
            ? $"\"{productName}\" is out of stock."
            : $"Only {available} of \"{productName}\" left in stock.");

    /// <summary>The domain refused the order (not enough stock, hidden product); its message says why.</summary>
    public static Error CannotPlace(string message) => new("Basket.CannotPlace", message);

    public static readonly Error TooManyPlacedOrders = new(
        "Order.TooManyPlacedOrders",
        $"You already have {Order.MaxPlacedOrdersPerCustomer} orders waiting to be paid or shipped. You can order again as soon as one of them has shipped or been cancelled.");

    /// <summary>Not "Basket.": the basket is fine, so the checkout page shows it (with the "send the link again" button).</summary>
    public static readonly Error EmailNotConfirmed = new(
        "Order.EmailNotConfirmed",
        "Please confirm your e-mail address before your first order. We sent you a link when you registered.");

    public static readonly Error HasOpenOrders = new(
        "Account.HasOpenOrders",
        "You have orders that are not delivered yet. Your account can be deleted once they are delivered or cancelled.");
}
