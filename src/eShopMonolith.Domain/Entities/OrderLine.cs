using eShopMonolith.Domain.Primitives;
using eShopMonolith.Domain.Services;
using eShopMonolith.Domain.ValueObjects;

namespace eShopMonolith.Domain.Entities;

/// <summary>
/// One line of an <see cref="Order"/>. Points to the real product (foreign key) and keeps a copy of its name and
/// price at checkout – the business needs to remember what was bought and paid, even if the product changes later.
/// </summary>
public sealed class OrderLine : Entity
{
    public Guid ProductId { get; private set; }
    public Product Product { get; private set; } = null!;

    /// <summary>The product's name when the order was placed.</summary>
    public string ProductName { get; private set; } = null!;

    /// <summary>What the customer pays per unit (after the discount, if any), frozen when the order was placed.</summary>
    public UnitPrice UnitPrice { get; private set; } = null!;

    /// <summary>The catalog price before the discount. Equal to <see cref="UnitPrice"/> without a discount.</summary>
    public UnitPrice ListUnitPrice { get; private set; } = null!;

    /// <summary>A copy of the discount's name; <c>null</c> without one. Later changes to the discount do not touch it.</summary>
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
