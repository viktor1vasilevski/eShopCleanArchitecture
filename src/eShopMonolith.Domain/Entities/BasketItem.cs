using eShopMonolith.Domain.Primitives;
using eShopMonolith.Domain.ValueObjects;

namespace eShopMonolith.Domain.Entities;

/// <summary>One product line of a <see cref="Basket"/>. Changed only through the basket.</summary>
public sealed class BasketItem : Entity
{
    public Guid ProductId { get; private set; }

    /// <summary>The product itself (a real navigation): checkout reads its price and takes its stock.</summary>
    public Product Product { get; private set; } = null!;

    public Quantity Quantity { get; private set; } = null!;

    // For EF Core only.
    private BasketItem() { }

    internal BasketItem(Product product, Quantity quantity)
    {
        Product = product;
        ProductId = product.Id;
        Quantity = quantity;
    }

    internal void SetQuantity(Quantity quantity) => Quantity = quantity;
}
