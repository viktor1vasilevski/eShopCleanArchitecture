using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Helpers;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Product;
using eShopMonolith.Application.Responses.Product;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Entities;

namespace eShopMonolith.Application.Services;

/// <summary>
/// Product management. Uses the specific <see cref="IProductRepository"/> only for the edit page and the
/// concurrency token; everything else goes through the generic repository methods it inherits.
/// </summary>
internal sealed class ProductService(
    IProductRepository products,
    IRepository<Category> categories,
    IUnitOfWork unitOfWork) : IProductService
{
    public Task<PagedResult<ProductListItemResponse>> GetPagedAsync(ProductListRequest request, CancellationToken cancellationToken = default)
    {
        var search = request.Search;
        var categoryId = request.CategoryId;
        var isActive = request.IsActive;

        return products.GetPagedAsync(
            request,
            // p.Category.Name: a navigation inside a projection becomes a JOIN; no Include needed.
            p => new ProductListItemResponse(
                p.Id, p.Name.Value, p.Category.Name.Value, p.Price.Value, p.Stock.Value, p.IsActive,
                p.Image != null ? p.Image.ImageId : null),
            filter: p => (search == null || p.Name.Value.Contains(search))
                && (categoryId == null || p.CategoryId == categoryId)
                && (isActive == null || p.IsActive == isActive),
            orderBy: q => q.OrderBy(p => p.Name.Value).ThenBy(p => p.Id),
            cancellationToken);
    }

    public async Task<Result<ProductResponse>> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var product = await products.GetForEditAsync(id, cancellationToken);
        return product is null
            ? Result.Failure<ProductResponse>(CatalogErrors.ProductNotFound)
            : Result.Success(product);
    }

    public Task<IReadOnlyList<ProductOptionResponse>> GetOptionsAsync(CancellationToken cancellationToken = default) =>
        products.GetAsync(
            p => new ProductOptionResponse(p.Id, p.Name.Value, p.Category.Name.Value, p.IsActive),
            orderBy: q => q.OrderBy(p => p.Name.Value).ThenBy(p => p.Id),
            cancellationToken: cancellationToken);

    public async Task<Result<Guid>> CreateAsync(CreateProductRequest request, CancellationToken cancellationToken = default)
    {
        var category = await categories.GetByIdAsync(request.CategoryId, cancellationToken);
        if (category is null)
            return Result.Failure<Guid>(CatalogErrors.CategoryNotFound);

        var created = DomainResult.Try(() => Product.Create(
            request.Name, request.Description, request.Price, request.Stock, category));
        if (created.IsFailure)
            return Result.Failure<Guid>(created.Error);

        products.Add(created.Value);
        var saved = await unitOfWork.SaveChangesAsync(cancellationToken);
        return saved.IsSuccess ? Result.Success(created.Value.Id) : Result.Failure<Guid>(saved.Error);
    }

    public async Task<Result> UpdateAsync(Guid id, UpdateProductRequest request, CancellationToken cancellationToken = default)
    {
        var product = await products.GetByIdAsync(id, cancellationToken);
        if (product is null)
            return Result.Failure(CatalogErrors.ProductNotFound);

        // A token that cannot be read cannot match the stored version either.
        if (!products.TrySetConcurrencyToken(product, request.ConcurrencyToken))
            return Result.Failure(CommonErrors.ConcurrencyConflict);

        Category? newCategory = null;
        if (request.CategoryId != product.CategoryId)
        {
            newCategory = await categories.GetByIdAsync(request.CategoryId, cancellationToken);
            if (newCategory is null)
                return Result.Failure(CatalogErrors.CategoryNotFound);
        }

        var changed = DomainResult.Try(() =>
        {
            product.UpdateDetails(request.Name, request.Description);
            product.ChangePrice(request.Price);
            product.SetStock(request.Stock);
            if (newCategory is not null)
                product.MoveToCategory(newCategory);
        });
        if (changed.IsFailure)
            return changed;

        return await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task<Result> SetActiveAsync(Guid id, bool isActive, CancellationToken cancellationToken = default)
    {
        var product = await products.GetByIdAsync(id, cancellationToken);
        if (product is null)
            return Result.Failure(CatalogErrors.ProductNotFound);

        if (isActive)
            product.Activate();
        else
            product.Deactivate();

        return await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task<CatalogStatsResponse> GetStatsAsync(CancellationToken cancellationToken = default) =>
        new(
            await categories.CountAsync(cancellationToken: cancellationToken),
            await products.CountAsync(cancellationToken: cancellationToken),
            await products.CountAsync(p => p.IsActive, cancellationToken));
}
