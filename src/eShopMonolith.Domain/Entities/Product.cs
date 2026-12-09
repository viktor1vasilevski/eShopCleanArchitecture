using eShopMonolith.Domain.Exceptions;
using eShopMonolith.Domain.Helpers;
using eShopMonolith.Domain.Primitives;
using eShopMonolith.Domain.ValueObjects;

namespace eShopMonolith.Domain.Entities;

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

    public Category Category { get; private set; } = null!;

    /// <summary>For queries (the rating); a review is created with <see cref="Review.Create"/>.</summary>
    public IReadOnlyCollection<Review> Reviews => _reviews.AsReadOnly();

    public ProductImage? Image { get; private set; }

    public bool IsInStock => !Stock.IsZero;

    public bool HasImage => Image is not null;

    // For EF Core only.
    private Product() { }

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

    public void SetStock(int quantity) => Stock = StockQuantity.Create(quantity);

    public void IncreaseStock(int quantity) => Stock = Stock.Add(quantity);

    /// <summary>Fails if there is not enough stock.</summary>
    public void DecreaseStock(int quantity) => Stock = Stock.Subtract(quantity);

    public void MoveToCategory(Category category)
    {
        if (category is null)
            throw new DomainException(DomainErrorCodes.ProductCategoryRequired, "Category is required.");

        Category = category;
        CategoryId = category.Id;
    }

    /// <summary>Returns the previous image, so its file can be deleted once the change is saved.</summary>
    public ProductImage? SetImage(ProductImage image)
    {
        ArgumentNullException.ThrowIfNull(image);

        var previous = Image;
        Image = image;
        return previous;
    }

    /// <summary>Returns the removed image, if there was one.</summary>
    public ProductImage? RemoveImage()
    {
        var previous = Image;
        Image = null;
        return previous;
    }

    public void Activate() => IsActive = true;

    public void Deactivate() => IsActive = false;
}
