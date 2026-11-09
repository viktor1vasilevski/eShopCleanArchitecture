using eShopMonolith.Domain.Exceptions;
using eShopMonolith.Domain.Primitives;
using eShopMonolith.Domain.ValueObjects;

namespace eShopMonolith.Domain.Entities;

/// <summary>
/// A customer's basket: which products and how many. It owns its lines – they are added, changed and removed only
/// through the basket. Prices are deliberately not stored: the basket always shows the current price; the order
/// freezes it at checkout.
/// </summary>
public sealed class Basket : Entity
{
    public const int MaxLines = 20;

    private readonly List<BasketItem> _items = [];

    public Guid CustomerId { get; private set; }
    public Customer Customer { get; private set; } = null!;

    public IReadOnlyList<BasketItem> Items => _items.AsReadOnly();

    public bool IsEmpty => _items.Count == 0;

    // For EF Core only.
    private Basket() { }

    public static Basket Create(Customer customer)
    {
        if (customer is null)
            throw new DomainException(DomainErrorCodes.BasketCustomerRequired, "Customer is required.");

        return new Basket { Customer = customer, CustomerId = customer.Id };
    }

    /// <summary>
    /// Adds units of an active product; a product already in the basket gets more units instead of a second line.
    /// Whether there is enough stock is checked at checkout (and gently by the service before that).
    /// </summary>
    public void AddItem(Product product, int quantity)
    {
        if (product is null)
            throw new DomainException(DomainErrorCodes.BasketProductRequired, "Product is required.");
        if (!product.IsActive)
            throw new DomainException(DomainErrorCodes.BasketProductNotAvailable, "This product is not available.");

        var existing = Find(product.Id);
        if (existing is not null)
        {
            existing.SetQuantity(Quantity.Create(existing.Quantity.Value + quantity));
            return;
        }

        if (_items.Count >= MaxLines)
            throw new DomainException(DomainErrorCodes.BasketTooManyLines, $"A basket can hold at most {MaxLines} different products.");

        _items.Add(new BasketItem(product, Quantity.Create(quantity)));
    }

    public void ChangeQuantity(Guid productId, int quantity)
    {
        var item = Find(productId)
            ?? throw new DomainException(DomainErrorCodes.BasketItemNotFound, "This product is not in your basket.");
        item.SetQuantity(Quantity.Create(quantity));
    }

    /// <summary>Removes a product. Removing one that is not there is fine (e.g. a double click).</summary>
    public void RemoveItem(Guid productId)
    {
        if (Find(productId) is { } item)
            _items.Remove(item);
    }

    public void Clear() => _items.Clear();

    private BasketItem? Find(Guid productId) => _items.FirstOrDefault(i => i.ProductId == productId);
}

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
