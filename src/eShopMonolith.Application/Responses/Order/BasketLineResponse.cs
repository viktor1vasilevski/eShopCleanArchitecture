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
