using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Helpers;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Category;
using eShopMonolith.Application.Responses.Category;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Entities;

namespace eShopMonolith.Application.Services;

/// <summary>
/// Category management: reads are projections (the product count comes through the <c>Products</c> navigation, no
/// <c>Include</c>), writes load the entity and save with the unit of work. Like products, an edit carries the row version
/// it was made on (<see cref="ICategoryRepository"/>, Phase 20).
/// </summary>
internal sealed class CategoryService(
    ICategoryRepository categories,
    IRepository<Product> products,
    IUnitOfWork unitOfWork) : ICategoryService
{
    public Task<PagedResult<CategoryListItemResponse>> GetPagedAsync(CategoryListRequest request, CancellationToken cancellationToken = default)
    {
        var search = request.Search;
        return categories.GetPagedAsync(
            request,
            c => new CategoryListItemResponse(c.Id, c.Name.Value, c.Description, c.Products.Count),
            filter: c => search == null || c.Name.Value.Contains(search),
            orderBy: q => q.OrderBy(c => c.Name.Value),
            cancellationToken);
    }

    public Task<IReadOnlyList<CategoryOptionResponse>> GetOptionsAsync(CancellationToken cancellationToken = default) =>
        categories.GetAsync(
            c => new CategoryOptionResponse(c.Id, c.Name.Value),
            orderBy: q => q.OrderBy(c => c.Name.Value),
            cancellationToken: cancellationToken);

    public async Task<Result<CategoryResponse>> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var category = await categories.GetForEditAsync(id, cancellationToken);
        return category is null
            ? Result.Failure<CategoryResponse>(CatalogErrors.CategoryNotFound)
            : Result.Success(category);
    }

    public async Task<Result<Guid>> CreateAsync(CreateCategoryRequest request, CancellationToken cancellationToken = default)
    {
        var created = DomainResult.Try(() => Category.Create(request.Name, request.Description));
        if (created.IsFailure)
            return Result.Failure<Guid>(created.Error);

        var category = created.Value;

        // Friendly check first; the unique index still protects against two requests at the same time.
        if (await NameTakenAsync(category.Name.Value, exceptId: null, cancellationToken))
            return Result.Failure<Guid>(CatalogErrors.CategoryNameTaken(category.Name.Value));

        categories.Add(category);
        var saved = await SaveAsync(category, cancellationToken);
        return saved.IsSuccess ? Result.Success(category.Id) : Result.Failure<Guid>(saved.Error);
    }

    public async Task<Result> UpdateAsync(Guid id, UpdateCategoryRequest request, CancellationToken cancellationToken = default)
    {
        var category = await categories.GetByIdAsync(id, cancellationToken);
        if (category is null)
            return Result.Failure(CatalogErrors.CategoryNotFound);

        // A token that cannot be read cannot match the stored version either.
        if (!categories.TrySetConcurrencyToken(category, request.ConcurrencyToken))
            return Result.Failure(CommonErrors.ConcurrencyConflict);

        var changed = DomainResult.Try(() =>
        {
            category.Rename(request.Name);
            category.UpdateDescription(request.Description);
        });
        if (changed.IsFailure)
            return changed;

        if (await NameTakenAsync(category.Name.Value, exceptId: id, cancellationToken))
            return Result.Failure(CatalogErrors.CategoryNameTaken(category.Name.Value));

        return await SaveAsync(category, cancellationToken);
    }

    public async Task<Result> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var category = await categories.GetByIdAsync(id, cancellationToken);
        if (category is null)
            return Result.Failure(CatalogErrors.CategoryNotFound);

        // Friendly check first; the foreign key (ON DELETE RESTRICT) still protects against a race.
        if (await products.ExistsAsync(p => p.CategoryId == id, cancellationToken))
            return Result.Failure(CatalogErrors.CategoryHasProducts);

        categories.Remove(category);
        return await SaveAsync(category, cancellationToken);
    }

    // SQL Server's default collation is case-insensitive – the same rule the unique index uses.
    private Task<bool> NameTakenAsync(string name, Guid? exceptId, CancellationToken cancellationToken) =>
        categories.ExistsAsync(c => c.Name.Value == name && (exceptId == null || c.Id != exceptId), cancellationToken);

    /// <summary>Saves and turns generic database errors into category-specific ones.</summary>
    private async Task<Result> SaveAsync(Category category, CancellationToken cancellationToken)
    {
        var saved = await unitOfWork.SaveChangesAsync(cancellationToken);
        if (saved.IsSuccess)
            return saved;

        if (saved.Error == CommonErrors.Duplicate)
            return Result.Failure(CatalogErrors.CategoryNameTaken(category.Name.Value));
        if (saved.Error == CommonErrors.InUse)
            return Result.Failure(CatalogErrors.CategoryHasProducts);

        return saved;
    }
}
