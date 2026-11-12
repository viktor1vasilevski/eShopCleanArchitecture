using eShopMonolith.Application.Requests.Category;
using eShopMonolith.Application.Responses.Category;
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
