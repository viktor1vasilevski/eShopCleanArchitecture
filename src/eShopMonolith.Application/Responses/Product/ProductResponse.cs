namespace eShopMonolith.Application.Responses.Product;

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
