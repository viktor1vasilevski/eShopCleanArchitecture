using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Helpers;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Product;
using eShopMonolith.Application.Responses.Product;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Application.Validations;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.ValueObjects;
using FluentValidation;

namespace eShopMonolith.Application.Services;

/// <summary>The data and the image of a product are saved together: one Save, one transaction for the database.</summary>
internal sealed class ProductService(
    IProductRepository products,
    IRepository<Category> categories,
    ProductImageFiles files,
    IUnitOfWork unitOfWork,
    IValidator<CreateProductRequest> createValidator,
    IValidator<UpdateProductRequest> updateValidator,
    IValidator<AddStockRequest> addStockValidator) : IProductService
{
    public Task<PagedResult<ProductListItemResponse>> GetPagedAsync(ProductListRequest request, CancellationToken cancellationToken = default)
    {
        var search = request.Search;
        var categoryId = request.CategoryId;
        var isActive = request.IsActive;

        return products.GetPagedAsync(
            request,
            // A navigation inside a projection becomes a JOIN; no Include needed.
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
        if (await createValidator.CheckAsync(request, cancellationToken) is { } invalid)
            return Result.Failure<Guid>(invalid);

        var category = await categories.GetByIdAsync(request.CategoryId, cancellationToken);
        if (category is null)
            return Result.Failure<Guid>(CatalogErrors.CategoryNotFound);

        var created = DomainResult.Try(() => Product.Create(
            request.Name, request.Description, request.Price, request.Stock, category));
        if (created.IsFailure)
            return Result.Failure<Guid>(created.Error);

        // The id is the domain's, so the image file can be written before the product is saved.
        var product = created.Value;
        ProductImage? image = null;
        if (request.StagedImageId is { } stagedImageId)
        {
            var stored = await files.StoreStagedAsync(product.Id, stagedImageId, cancellationToken);
            if (stored.IsFailure)
                return Result.Failure<Guid>(stored.Error);

            image = stored.Value;
            product.SetImage(image);
        }

        products.Add(product);
        var saved = await unitOfWork.SaveChangesAsync(cancellationToken);
        await files.CleanUpAsync(saved, added: image, replaced: null, request.StagedImageId);
        return saved.IsSuccess ? Result.Success(product.Id) : Result.Failure<Guid>(saved.Error);
    }

    public async Task<Result> UpdateAsync(Guid id, UpdateProductRequest request, CancellationToken cancellationToken = default)
    {
        if (await updateValidator.CheckAsync(request, cancellationToken) is { } invalid)
            return Result.Failure(invalid);

        var product = await products.GetByIdAsync(id, cancellationToken);
        if (product is null)
            return Result.Failure(CatalogErrors.ProductNotFound);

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

        // Only once the data is valid: no file is written for a form that comes back with an error.
        ProductImage? added = null;
        ProductImage? replaced = null;
        if (request.StagedImageId is { } stagedImageId)
        {
            var stored = await files.StoreStagedAsync(product.Id, stagedImageId, cancellationToken);
            if (stored.IsFailure)
                return stored;

            added = stored.Value;
            replaced = product.SetImage(added);
        }
        else if (request.RemoveImage)
        {
            replaced = product.RemoveImage();
        }

        var saved = await unitOfWork.SaveChangesAsync(cancellationToken);
        await files.CleanUpAsync(saved, added, replaced, request.StagedImageId);
        return saved;
    }

    public async Task<Result<StockAddedResponse>> AddStockAsync(Guid id, AddStockRequest request, CancellationToken cancellationToken = default)
    {
        if (await addStockValidator.CheckAsync(request, cancellationToken) is { } invalid)
            return Result.Failure<StockAddedResponse>(invalid);

        StockAddedResponse? added = null;
        string? savedVersion = null;
        var saved = await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var product = await products.GetForStockChangeAsync(id, ct);
            if (product is null)
                return Result.Failure(CatalogErrors.ProductNotFound);

            var increased = DomainResult.Try(() => product.IncreaseStock(request.Quantity));
            if (increased.IsFailure)
                return increased;

            var result = await unitOfWork.SaveChangesAsync(ct);
            added = new StockAddedResponse(product.Name.Value, product.Stock.Value);
            savedVersion = products.GetConcurrencyToken(product);
            return result;
        },
        // Repeated, "20 more" would be 40. Our version still there means it was saved; a sale right after it hides that.
        isCommitted: async ct => (await products.GetForEditAsync(id, ct))?.ConcurrencyToken == savedVersion,
        cancellationToken: cancellationToken);

        return saved.IsSuccess ? Result.Success(added!) : Result.Failure<StockAddedResponse>(saved.Error);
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
