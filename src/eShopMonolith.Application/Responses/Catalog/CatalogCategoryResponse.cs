namespace eShopMonolith.Application.Responses.Catalog;

/// <summary>A category in the shop's filter, with the number of active products in it.</summary>
public sealed record CatalogCategoryResponse(Guid Id, string Name, string? Description, int ProductCount);
