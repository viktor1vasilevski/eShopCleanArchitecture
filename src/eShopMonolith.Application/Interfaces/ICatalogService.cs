using eShopMonolith.Application.Requests.Catalog;
using eShopMonolith.Application.Responses.Catalog;
using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Interfaces;

/// <summary>For customers: a hidden product behaves as if it does not exist.</summary>
public interface ICatalogService
{
    /// <summary>Whether a search also finds products by meaning (a model is configured), or by name only.</summary>
    bool SearchesByMeaning { get; }

    Task<PagedResult<CatalogProductResponse>> GetProductsAsync(CatalogProductListRequest request, CancellationToken cancellationToken = default);

    Task<Result<CatalogProductDetailsResponse>> GetProductAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Only those with an active product, ordered by name.</summary>
    Task<IReadOnlyList<CatalogCategoryResponse>> GetCategoriesAsync(CancellationToken cancellationToken = default);
}
