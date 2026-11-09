using eShopMonolith.Application.Responses.Review;
using eShopMonolith.Domain.Enums;

namespace eShopMonolith.Application.Responses.Order;

/// <summary>A basket line with the product's current data (one query, through <c>BasketItem.Product</c>) and price.</summary>
/// <param name="ImageId"><c>null</c> without an image, or when the product is hidden (its image is not served).</param>
/// <param name="UnitPrice">What one unit costs now, after the best active discount.</param>
/// <param name="ListUnitPrice">The catalog price before the discount.</param>
public sealed record BasketLineResponse(
    Guid ProductId,
    string Name,
    Guid? ImageId,
    decimal UnitPrice,
    decimal ListUnitPrice,
    string? DiscountName,
    string? DiscountLabel,
    int Quantity,
    int AvailableStock,
    bool IsAvailable)
{
    public bool HasDiscount => ListUnitPrice > UnitPrice;
    public decimal LineTotal => UnitPrice * Quantity;
    public decimal ListLineTotal => ListUnitPrice * Quantity;

    /// <summary>Why this line blocks checkout, or <c>null</c>.</summary>
    public string? Problem => this switch
    {
        { IsAvailable: false } => "This product is no longer available. Remove it to continue.",
        { AvailableStock: 0 } => "Out of stock. Remove it to continue.",
        _ when Quantity > AvailableStock => $"Only {AvailableStock} left in stock. Lower the quantity to continue.",
        _ => null,
    };
}

public sealed record BasketResponse(IReadOnlyList<BasketLineResponse> Lines)
{
    public static BasketResponse Empty { get; } = new([]);

    public bool IsEmpty => Lines.Count == 0;
    public int ItemCount => Lines.Sum(l => l.Quantity);
    public decimal Total => Lines.Where(l => l.Problem is null).Sum(l => l.LineTotal);

    /// <summary>The lines that can be ordered, at list prices.</summary>
    public decimal Subtotal => Lines.Where(l => l.Problem is null).Sum(l => l.ListLineTotal);

    /// <summary>How much the discounts save on the lines that can be ordered.</summary>
    public decimal Savings => Subtotal - Total;
    public bool CanCheckout => !IsEmpty && Lines.All(l => l.Problem is null);
}

/// <summary>An order in a list.</summary>
/// <param name="CustomerUserId">The customer's Identity user id; <c>null</c> if the customer deleted their account.</param>
public sealed record OrderSummaryResponse(
    Guid Id,
    string Number,
    DateTime PlacedAtUtc,
    OrderStatus Status,
    decimal Total,
    int ItemCount,
    string? CustomerUserId,
    string RecipientName);

public sealed record DeliveryAddressResponse(string FullName, string Street, string City, string PostalCode, string Country, string Phone);

/// <param name="UnitPrice">What the customer paid per unit, frozen at checkout.</param>
/// <param name="ListUnitPrice">The catalog price before the discount, frozen at checkout.</param>
/// <param name="DiscountName">The discount that was applied, frozen at checkout; <c>null</c> without one.</param>
public sealed record OrderLineResponse(
    Guid ProductId, string ProductName, decimal UnitPrice, int Quantity, decimal ListUnitPrice, string? DiscountName)
{
    public bool HasDiscount => ListUnitPrice > UnitPrice;
    public decimal LineTotal => UnitPrice * Quantity;
    public decimal ListLineTotal => ListUnitPrice * Quantity;
}

public sealed record OrderDetailsResponse(
    Guid Id,
    string Number,
    DateTime PlacedAtUtc,
    DateTime? UpdatedAtUtc,
    OrderStatus Status,
    decimal Total,
    string? CustomerUserId,
    DeliveryAddressResponse DeliveryAddress,
    IReadOnlyList<OrderLineResponse> Lines)
{
    public bool CanBeCancelled => Status == OrderStatus.Placed;

    /// <summary>The lines at list prices, before discounts.</summary>
    public decimal Subtotal => Lines.Sum(l => l.ListLineTotal);

    public decimal DiscountTotal => Subtotal - Total;
}

/// <summary>A row in the admin's customer list: the account (Identity) and the shop's counts, from one query.</summary>
public sealed record CustomerSummaryResponse(
    string UserId,
    string Email,
    string DisplayName,
    DateTime RegisteredAtUtc,
    bool IsBlocked,
    int OrderCount,
    int ReviewCount);

public sealed record CustomerDetailsResponse(
    CustomerSummaryResponse Customer,
    IReadOnlyList<OrderSummaryResponse> Orders,
    IReadOnlyList<MyReviewResponse> Reviews);
