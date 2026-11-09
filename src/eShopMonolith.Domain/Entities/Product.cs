using eShopMonolith.Domain.Exceptions;
using eShopMonolith.Domain.Helpers;
using eShopMonolith.Domain.Primitives;
using eShopMonolith.Domain.ValueObjects;

namespace eShopMonolith.Domain.Entities;

/// <summary>
/// A product in the catalog. Every change goes through a method named after its intent,
/// so each rule lives in one place and the entity can never be in an invalid state.
/// </summary>
public sealed class Product : Entity
{
    public const int DescriptionMaxLength = 4000;

    private readonly List<Review> _reviews = [];

    public ProductName Name { get; private set; } = null!;
    public string? Description { get; private set; }
    public UnitPrice Price { get; private set; } = null!;
    public StockQuantity Stock { get; private set; } = null!;

    /// <summary>Inactive products are hidden from customers but kept, because orders and reviews refer to them.</summary>
    public bool IsActive { get; private set; }

    public Guid CategoryId { get; private set; }

    /// <summary>A real navigation (plain monolith): the category is in the same database and context.</summary>
    public Category Category { get; private set; } = null!;

    /// <summary>
    /// The reviews of this product – a navigation for <b>queries</b> (rating average and count), not for changes.
    /// A review is created with <see cref="Review.Create"/>. Not loaded unless a query asks for it.
    /// </summary>
    public IReadOnlyCollection<Review> Reviews => _reviews.AsReadOnly();

    /// <summary>The product's single image, or <c>null</c> if it has none.</summary>
    public ProductImage? Image { get; private set; }

    public bool IsInStock => !Stock.IsZero;

    public bool HasImage => Image is not null;

    // For EF Core only.
    private Product() { }

    /// <summary>Creates an active product in <paramref name="category"/>.</summary>
    public static Product Create(string name, string? description, decimal price, int stock, Category category)
    {
        var product = new Product();
        product.UpdateDetails(name, description);
        product.ChangePrice(price);
        product.SetStock(stock);
        product.MoveToCategory(category);
        product.IsActive = true;
        return product;
    }

    public void UpdateDetails(string name, string? description)
    {
        Name = ProductName.Create(name);
        Description = DomainGuard.OptionalText(
            description, DescriptionMaxLength, DomainErrorCodes.ProductDescriptionTooLong, "Product description");
    }

    public void ChangePrice(decimal price) => Price = UnitPrice.Create(price);

    /// <summary>Sets the stock to a counted value, e.g. after a stock-take or when the admin edits it.</summary>
    public void SetStock(int quantity) => Stock = StockQuantity.Create(quantity);

    /// <summary>Adds received units.</summary>
    public void IncreaseStock(int quantity) => Stock = Stock.Add(quantity);

    /// <summary>Removes units, e.g. when they are sold. Fails if there is not enough stock.</summary>
    public void DecreaseStock(int quantity) => Stock = Stock.Subtract(quantity);

    public void MoveToCategory(Category category)
    {
        if (category is null)
            throw new DomainException(DomainErrorCodes.ProductCategoryRequired, "Category is required.");

        Category = category;
        CategoryId = category.Id;
    }

    /// <summary>
    /// Sets or replaces the product's image. Returns the previous image (or <c>null</c>), so the caller can
    /// delete its file once the change is saved.
    /// </summary>
    public ProductImage? SetImage(ProductImage image)
    {
        ArgumentNullException.ThrowIfNull(image);

        var previous = Image;
        Image = image;
        return previous;
    }

    /// <summary>Removes the image. Returns the removed image (or <c>null</c> if there was none).</summary>
    public ProductImage? RemoveImage()
    {
        var previous = Image;
        Image = null;
        return previous;
    }

    public void Activate() => IsActive = true;

    public void Deactivate() => IsActive = false;
}
