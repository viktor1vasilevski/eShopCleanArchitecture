using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Responses.Product;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Entities;

namespace eShopMonolith.Application.Services;

internal sealed class ProductImageService(
    IProductRepository products,
    ProductImageFiles files,
    IProductImageDownloader downloader,
    IUnitOfWork unitOfWork) : IProductImageService
{
    public Task<Result<Guid>> StageAsync(Stream content, CancellationToken cancellationToken = default) =>
        files.StageAsync(content, cancellationToken);

    public async Task<Result<ProductImageContent>> GetStagedAsync(Guid stagedImageId, CancellationToken cancellationToken = default)
    {
        var file = await files.OpenAsync(ProductImageFiles.StagedName(stagedImageId), cancellationToken);
        return file is null
            ? Result.Failure<ProductImageContent>(CatalogErrors.StagedImageNotFound)
            : Result.Success(file);
    }

    public async Task<Result> SetFromUrlAsync(Guid productId, string imageUrl, string concurrencyToken, CancellationToken cancellationToken = default)
    {
        // The product and the token's format first: no download for a request that cannot succeed.
        var found = await FindAsync(productId, concurrencyToken, cancellationToken);
        if (found.IsFailure)
            return found;

        var downloaded = await downloader.DownloadAsync(imageUrl, cancellationToken);
        if (downloaded.IsFailure)
            return downloaded;

        var product = found.Value;
        await using var content = downloaded.Value;
        var stored = await files.StoreAsync(product.Id, content, cancellationToken);
        if (stored.IsFailure)
            return stored;

        var previous = product.SetImage(stored.Value);
        var saved = await unitOfWork.SaveChangesAsync(cancellationToken);
        await files.CleanUpAsync(saved, added: stored.Value, replaced: previous);
        return saved;
    }

    public async Task<Result> RemoveAsync(Guid productId, string concurrencyToken, CancellationToken cancellationToken = default)
    {
        var found = await FindAsync(productId, concurrencyToken, cancellationToken);
        if (found.IsFailure)
            return found;

        var removed = found.Value.RemoveImage();
        if (removed is null)
            return Result.Success();

        var saved = await unitOfWork.SaveChangesAsync(cancellationToken);
        await files.CleanUpAsync(saved, added: null, replaced: removed);
        return saved;
    }

    public async Task<Result<ProductImageContent>> GetAsync(
        Guid productId, Guid imageId, bool includeHidden, CancellationToken cancellationToken = default)
    {
        var location = await products.FirstOrDefaultAsync(
            p => new { p.Image!.BlobName, p.IsActive },
            filter: p => p.Id == productId && p.Image != null && p.Image.ImageId == imageId,
            cancellationToken);

        if (location is null || (!location.IsActive && !includeHidden))
            return Result.Failure<ProductImageContent>(CatalogErrors.ImageNotFound);

        var file = await files.OpenAsync(location.BlobName, cancellationToken);
        return file is null
            ? Result.Failure<ProductImageContent>(CatalogErrors.ImageNotFound)
            : Result.Success(file);
    }

    /// <summary>An unreadable token fails here; an old one when saving (the row version).</summary>
    private async Task<Result<Product>> FindAsync(Guid productId, string concurrencyToken, CancellationToken cancellationToken)
    {
        var product = await products.GetByIdAsync(productId, cancellationToken);
        if (product is null)
            return Result.Failure<Product>(CatalogErrors.ProductNotFound);

        return products.TrySetConcurrencyToken(product, concurrencyToken)
            ? Result.Success(product)
            : Result.Failure<Product>(CommonErrors.ConcurrencyConflict);
    }
}
