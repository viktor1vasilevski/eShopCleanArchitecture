namespace eShopMonolith.Application.Responses.Order;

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
