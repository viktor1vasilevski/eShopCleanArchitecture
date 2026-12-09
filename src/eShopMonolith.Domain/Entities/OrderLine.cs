using eShopMonolith.Domain.Primitives;
using eShopMonolith.Domain.Services;
using eShopMonolith.Domain.ValueObjects;

namespace eShopMonolith.Domain.Entities;

/// <summary>
/// Points to the real product and keeps a copy of its name and price at checkout: what was bought and paid must not
/// change when the product does.
/// </summary>
public sealed class OrderLine : Entity
{
    public Guid ProductId { get; private set; }
    public Product Product { get; private set; } = null!;

    public string ProductName { get; private set; } = null!;

    /// <summary>What the customer pays per unit, after the discount.</summary>
    public UnitPrice UnitPrice { get; private set; } = null!;

    /// <summary>Before the discount; equal to <see cref="UnitPrice"/> without one.</summary>
    public UnitPrice ListUnitPrice { get; private set; } = null!;

    /// <summary>A copy; <c>null</c> without a discount.</summary>
    public string? DiscountName { get; private set; }

    public Quantity Quantity { get; private set; } = null!;

    public decimal LineTotal => UnitPrice.Value * Quantity.Value;

    public decimal ListLineTotal => ListUnitPrice.Value * Quantity.Value;

    // For EF Core only.
    private OrderLine() { }

    internal OrderLine(Product product, Quantity quantity, PriceQuote price)
    {
        Product = product;
        ProductId = product.Id;
        ProductName = product.Name.Value;
        // New instances: owned values must not be shared between entities.
        UnitPrice = UnitPrice.Create(price.FinalPrice);
        ListUnitPrice = UnitPrice.Create(price.ListPrice);
        DiscountName = price.HasDiscount && price.DiscountName is not null ? ValueObjects.DiscountName.Create(price.DiscountName).Value : null;
        Quantity = quantity;
    }
}
