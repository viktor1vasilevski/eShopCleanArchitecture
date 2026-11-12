using eShopMonolith.Application.Requests.Shared;

namespace eShopMonolith.Application.Requests.Product;

/// <summary>Lists products for the admin. <see cref="PagedRequest.Search"/> matches the product name.</summary>
public sealed record ProductListRequest : PagedRequest
{
    public Guid? CategoryId { get; init; }

    /// <summary><c>null</c> = all, <c>true</c> = only active, <c>false</c> = only inactive.</summary>
    public bool? IsActive { get; init; }
}
