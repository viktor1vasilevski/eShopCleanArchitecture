using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Constants;

public static class CatalogErrors
{
    public static readonly Error CategoryNotFound = new("Category.NotFound", "The category was not found.");
    public static readonly Error ProductNotFound = new("Product.NotFound", "The product was not found.");

    public static readonly Error CategoryHasProducts = new(
        "Category.HasProducts", "The category still has products. Move them to another category first.");

    public static Error CategoryNameTaken(string name) =>
        new("Category.NameTaken", $"A category named '{name}' already exists.");
}
