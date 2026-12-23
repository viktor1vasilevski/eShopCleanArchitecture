using eShopMonolith.Application.Requests.Product;
using eShopMonolith.Application.Responses.Product;
using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Interfaces;

/// <summary>Requests are validated by the caller (FluentValidation).</summary>
public interface IProductService
{
    Task<PagedResult<ProductListItemResponse>> GetPagedAsync(ProductListRequest request, CancellationToken cancellationToken = default);

    Task<Result<ProductResponse>> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Also hidden ones, ordered by name.</summary>
    Task<IReadOnlyList<ProductOptionResponse>> GetOptionsAsync(CancellationToken cancellationToken = default);

    Task<Result<Guid>> CreateAsync(CreateProductRequest request, CancellationToken cancellationToken = default);

    /// <summary>A concurrency conflict if it was changed since it was loaded.</summary>
    Task<Result> UpdateAsync(Guid id, UpdateProductRequest request, CancellationToken cancellationToken = default);

    /// <summary>Adds to whatever is in stock at that moment, so a sale meanwhile is no conflict.</summary>
    Task<Result<StockAddedResponse>> AddStockAsync(Guid id, AddStockRequest request, CancellationToken cancellationToken = default);

    Task<Result> SetActiveAsync(Guid id, bool isActive, CancellationToken cancellationToken = default);

    Task<CatalogStatsResponse> GetStatsAsync(CancellationToken cancellationToken = default);
}
