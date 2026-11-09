using eShopMonolith.Domain.Services;

namespace eShopMonolith.Application.Responses.Catalog;

/// <summary>A product card in the shop.</summary>
/// <param name="ListPrice">The catalog price, before discounts.</param>
/// <param name="RatingAverage">Average of the approved reviews, or <c>null</c> without any.</param>
public sealed record CatalogProductResponse(
    Guid Id,
    string Name,
    string? Description,
    decimal ListPrice,
    bool IsInStock,
    Guid CategoryId,
    string CategoryName,
    Guid? ImageId,
    double? RatingAverage,
    int RatingCount)
{
    public bool HasReviews => RatingCount > 0;

    /// <summary>The price with the best active discount. Without pricing it is the list price.</summary>
    public PriceQuote Price
    {
        get => field ??= PriceQuote.Regular(ListPrice);
        init;
    }
}

/// <summary>The product page in the shop.</summary>
/// <param name="ListPrice">The catalog price, before discounts.</param>
/// <param name="RatingAverage">Average of the approved reviews, or <c>null</c> without any.</param>
public sealed record CatalogProductDetailsResponse(
    Guid Id,
    string Name,
    string? Description,
    decimal ListPrice,
    int Stock,
    Guid CategoryId,
    string CategoryName,
    Guid? ImageId,
    double? RatingAverage,
    int RatingCount)
{
    public bool IsInStock => Stock > 0;

    public bool HasReviews => RatingCount > 0;

    /// <summary>The price with the best active discount. Without pricing it is the list price.</summary>
    public PriceQuote Price
    {
        get => field ??= PriceQuote.Regular(ListPrice);
        init;
    }
}

/// <summary>A category in the shop's filter, with the number of active products in it.</summary>
public sealed record CatalogCategoryResponse(Guid Id, string Name, string? Description, int ProductCount);
