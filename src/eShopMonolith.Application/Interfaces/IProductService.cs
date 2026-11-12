using eShopMonolith.Application.Requests.Product;
using eShopMonolith.Application.Responses.Product;
using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Interfaces;

/// <summary>Product management (admin). Requests are expected to be validated by the caller (FluentValidation).</summary>
public interface IProductService
{
    Task<PagedResult<ProductListItemResponse>> GetPagedAsync(ProductListRequest request, CancellationToken cancellationToken = default);

    Task<Result<ProductResponse>> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>All products (also hidden ones) ordered by name, for drop-downs.</summary>
    Task<IReadOnlyList<ProductOptionResponse>> GetOptionsAsync(CancellationToken cancellationToken = default);

    /// <summary>Creates an active product and returns its id.</summary>
    Task<Result<Guid>> CreateAsync(CreateProductRequest request, CancellationToken cancellationToken = default);

    /// <summary>Updates a product. Fails with a concurrency conflict if it was changed since it was loaded.</summary>
    Task<Result> UpdateAsync(Guid id, UpdateProductRequest request, CancellationToken cancellationToken = default);

    /// <summary>Shows (<paramref name="isActive"/> = true) or hides the product from customers.</summary>
    Task<Result> SetActiveAsync(Guid id, bool isActive, CancellationToken cancellationToken = default);

    /// <summary>Counters for the dashboard.</summary>
    Task<CatalogStatsResponse> GetStatsAsync(CancellationToken cancellationToken = default);
}
