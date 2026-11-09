namespace eShopMonolith.Application.Responses.Product;

public sealed record ProductListItemResponse(
    Guid Id,
    string Name,
    string CategoryName,
    decimal Price,
    int Stock,
    bool IsActive);

/// <summary>A product for the admin's edit page.</summary>
/// <param name="ConcurrencyToken">Opaque value to send back with an update (see <c>UpdateProductRequest</c>).</param>
public sealed record ProductResponse(
    Guid Id,
    string Name,
    string? Description,
    decimal Price,
    int Stock,
    bool IsActive,
    Guid CategoryId,
    string CategoryName,
    string ConcurrencyToken,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc);

/// <summary>Counters for the admin dashboard.</summary>
public sealed record CatalogStatsResponse(int CategoryCount, int ProductCount, int ActiveProductCount)
{
    public int HiddenProductCount => ProductCount - ActiveProductCount;
}
