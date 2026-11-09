namespace eShopMonolith.Application.Responses.Product;

public sealed record ProductListItemResponse(
    Guid Id,
    string Name,
    string CategoryName,
    decimal Price,
    int Stock,
    bool IsActive,
    Guid? ImageId);

/// <summary>An image file opened for reading. Whoever receives it must dispose <see cref="Content"/>.</summary>
public sealed record ProductImageContent(Stream Content, string ContentType);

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
    Guid? ImageId,
    string ConcurrencyToken,
    DateTime CreatedAtUtc,
    DateTime? UpdatedAtUtc);

/// <summary>A product for drop-downs (e.g. the discount form).</summary>
public sealed record ProductOptionResponse(Guid Id, string Name, string CategoryName, bool IsActive);

/// <summary>Counters for the admin dashboard.</summary>
public sealed record CatalogStatsResponse(int CategoryCount, int ProductCount, int ActiveProductCount)
{
    public int HiddenProductCount => ProductCount - ActiveProductCount;
}
