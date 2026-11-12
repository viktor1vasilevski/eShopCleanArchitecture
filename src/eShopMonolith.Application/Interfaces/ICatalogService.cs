using eShopMonolith.Application.Requests.Catalog;
using eShopMonolith.Application.Responses.Catalog;
using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Interfaces;

/// <summary>
/// The customer-facing, read-only view of the catalog. Only active products are ever returned;
/// a hidden product behaves as if it does not exist.
/// </summary>
public interface ICatalogService
{
    Task<PagedResult<CatalogProductResponse>> GetProductsAsync(CatalogProductListRequest request, CancellationToken cancellationToken = default);

    Task<Result<CatalogProductDetailsResponse>> GetProductAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Categories that have at least one active product, ordered by name.</summary>
    Task<IReadOnlyList<CatalogCategoryResponse>> GetCategoriesAsync(CancellationToken cancellationToken = default);
}
