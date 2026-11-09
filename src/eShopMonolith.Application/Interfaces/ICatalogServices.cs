using eShopMonolith.Application.Requests.Catalog;
using eShopMonolith.Application.Requests.Category;
using eShopMonolith.Application.Requests.Product;
using eShopMonolith.Application.Responses.Catalog;
using eShopMonolith.Application.Responses.Category;
using eShopMonolith.Application.Responses.Product;
using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Interfaces;

/// <summary>Category management (admin). Requests are expected to be validated by the caller (FluentValidation).</summary>
public interface ICategoryService
{
    Task<PagedResult<CategoryListItemResponse>> GetPagedAsync(CategoryListRequest request, CancellationToken cancellationToken = default);

    /// <summary>All categories ordered by name, for drop-downs and filters.</summary>
    Task<IReadOnlyList<CategoryOptionResponse>> GetOptionsAsync(CancellationToken cancellationToken = default);

    Task<Result<CategoryResponse>> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Creates a category and returns its id. Fails if the name is already used.</summary>
    Task<Result<Guid>> CreateAsync(CreateCategoryRequest request, CancellationToken cancellationToken = default);

    Task<Result> UpdateAsync(Guid id, UpdateCategoryRequest request, CancellationToken cancellationToken = default);

    /// <summary>Deletes an empty category. Fails if it still has products.</summary>
    Task<Result> DeleteAsync(Guid id, CancellationToken cancellationToken = default);
}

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
