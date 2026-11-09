using eShopMonolith.Application.Requests.Shared;

namespace eShopMonolith.Application.Requests.Product;

/// <summary>Lists products for the admin. <see cref="PagedRequest.Search"/> matches the product name.</summary>
public sealed record ProductListRequest : PagedRequest
{
    public Guid? CategoryId { get; init; }

    /// <summary><c>null</c> = all, <c>true</c> = only active, <c>false</c> = only inactive.</summary>
    public bool? IsActive { get; init; }
}

public sealed record CreateProductRequest(
    string Name,
    string? Description,
    decimal Price,
    int Stock,
    Guid CategoryId);

/// <param name="ConcurrencyToken">
/// The value from <c>ProductResponse.ConcurrencyToken</c> when the edit form was opened.
/// If the product was saved by someone else since then, the update fails instead of overwriting their change.
/// </param>
public sealed record UpdateProductRequest(
    string Name,
    string? Description,
    decimal Price,
    int Stock,
    Guid CategoryId,
    string ConcurrencyToken);
