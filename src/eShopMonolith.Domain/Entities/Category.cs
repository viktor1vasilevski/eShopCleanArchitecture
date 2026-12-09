using eShopMonolith.Domain.Exceptions;
using eShopMonolith.Domain.Helpers;
using eShopMonolith.Domain.Primitives;
using eShopMonolith.Domain.ValueObjects;

namespace eShopMonolith.Domain.Entities;

/// <summary>
/// A flat category. "Unique name" and "delete only when empty" need the database: the service checks them, a unique
/// index and a foreign key enforce them.
/// </summary>
public sealed class Category : Entity
{
    public const int DescriptionMaxLength = 1000;

    private readonly List<Product> _products = [];

    public CategoryName Name { get; private set; } = null!;
    public string? Description { get; private set; }

    /// <summary>For queries; a product is not a child of its category (see <see cref="Product.MoveToCategory"/>).</summary>
    public IReadOnlyCollection<Product> Products => _products.AsReadOnly();

    // For EF Core only.
    private Category() { }

    public static Category Create(string name, string? description)
    {
        var category = new Category();
        category.Rename(name);
        category.UpdateDescription(description);
        return category;
    }

    public void Rename(string name) => Name = CategoryName.Create(name);

    public void UpdateDescription(string? description) =>
        Description = DomainGuard.OptionalText(
            description, DescriptionMaxLength, DomainErrorCodes.CategoryDescriptionTooLong, "Category description");
}
