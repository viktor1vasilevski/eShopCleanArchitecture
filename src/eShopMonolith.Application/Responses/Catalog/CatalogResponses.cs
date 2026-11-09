namespace eShopMonolith.Application.Responses.Catalog;

/// <summary>A product card in the shop.</summary>
public sealed record CatalogProductResponse(
    Guid Id,
    string Name,
    string? Description,
    decimal Price,
    bool IsInStock,
    Guid CategoryId,
    string CategoryName,
    Guid? ImageId);

/// <summary>The product page in the shop.</summary>
public sealed record CatalogProductDetailsResponse(
    Guid Id,
    string Name,
    string? Description,
    decimal Price,
    int Stock,
    Guid CategoryId,
    string CategoryName,
    Guid? ImageId)
{
    public bool IsInStock => Stock > 0;
}

/// <summary>A category in the shop's filter, with the number of active products in it.</summary>
public sealed record CatalogCategoryResponse(Guid Id, string Name, string? Description, int ProductCount);
