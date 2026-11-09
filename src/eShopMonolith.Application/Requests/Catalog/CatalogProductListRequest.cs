using eShopMonolith.Application.Requests.Shared;

namespace eShopMonolith.Application.Requests.Catalog;

/// <summary>What a customer browses: active products, optionally in one category, searched by name.</summary>
public sealed record CatalogProductListRequest : PagedRequest
{
    public Guid? CategoryId { get; init; }
}
