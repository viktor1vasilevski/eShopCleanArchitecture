using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Helpers;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Responses.Product;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.ValueObjects;

namespace eShopMonolith.Application.Services;

/// <summary>
/// Database and blob store cannot share a transaction, so: upload the new file, save, then delete the old one. On any
/// failure the database still points to a file that exists; at worst an unused file is left behind.
/// </summary>
internal sealed class ProductImageService(
    IProductRepository products,
    IProductImageStorage storage,
    IProductImageDownloader downloader,
    IUnitOfWork unitOfWork) : IProductImageService
{
    /// <summary>Used when the bytes are not a supported image, so the domain rejects it with its own message.</summary>
    private const string UnknownContentType = "application/octet-stream";

    public async Task<Result> UploadAsync(Guid productId, Stream content, string? concurrencyToken, CancellationToken cancellationToken = default)
    {
        var product = await FindAsync(productId, concurrencyToken, cancellationToken);
        return product.IsFailure ? product : await StoreAsync(product.Value, content, cancellationToken);
    }

    public async Task<Result> SetFromUrlAsync(Guid productId, string imageUrl, string concurrencyToken, CancellationToken cancellationToken = default)
    {
        // The product and the token's format first: no download for a request that cannot succeed.
        var product = await FindAsync(productId, concurrencyToken, cancellationToken);
        if (product.IsFailure)
            return product;

        var downloaded = await downloader.DownloadAsync(imageUrl, cancellationToken);
        if (downloaded.IsFailure)
            return downloaded;

        await using var content = downloaded.Value;
        return await StoreAsync(product.Value, content, cancellationToken);
    }

    /// <summary>An unreadable token fails here; an old one when saving (the row version).</summary>
    private async Task<Result<Product>> FindAsync(Guid productId, string? concurrencyToken, CancellationToken cancellationToken)
    {
        var product = await products.GetByIdAsync(productId, cancellationToken);
        if (product is null)
            return Result.Failure<Product>(CatalogErrors.ProductNotFound);

        if (concurrencyToken is not null && !products.TrySetConcurrencyToken(product, concurrencyToken))
            return Result.Failure<Product>(CommonErrors.ConcurrencyConflict);

        return Result.Success(product);
    }

    private async Task<Result> StoreAsync(Product product, Stream content, CancellationToken cancellationToken)
    {
        var productId = product.Id;

        // The header is read first and the whole file uploaded afterwards, so the stream must be rewindable.
        await using var buffered = content.CanSeek ? null : await BufferAsync(content, cancellationToken);
        var file = buffered ?? content;

        var header = new byte[ImageFormatDetector.HeaderLength];
        var headerLength = await file.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, cancellationToken);
        var contentType = ImageFormatDetector.Detect(header.AsSpan(0, headerLength)) ?? UnknownContentType;
        file.Position = 0;

        // The real length, not the one the client claimed.
        var created = DomainResult.Try(() => ProductImage.Create(productId, contentType, file.Length));
        if (created.IsFailure)
            return created;
        var image = created.Value;

        var uploaded = await storage.UploadAsync(image.BlobName, file, image.ContentType, cancellationToken);
        if (uploaded.IsFailure)
            return uploaded;

        var previous = product.SetImage(image);
        var saved = await unitOfWork.SaveChangesAsync(cancellationToken);
        if (saved.IsFailure)
        {
            // The product still points to the old file; the new one is not needed.
            await storage.DeleteAsync(image.BlobName, CancellationToken.None);
            return saved;
        }

        if (previous is not null)
            await storage.DeleteAsync(previous.BlobName, CancellationToken.None);

        return Result.Success();
    }

    public async Task<Result> RemoveAsync(Guid productId, string? concurrencyToken, CancellationToken cancellationToken = default)
    {
        var found = await FindAsync(productId, concurrencyToken, cancellationToken);
        if (found.IsFailure)
            return found;

        var product = found.Value;
        var removed = product.RemoveImage();
        if (removed is null)
            return Result.Success();

        var saved = await unitOfWork.SaveChangesAsync(cancellationToken);
        if (saved.IsFailure)
            return saved;

        await storage.DeleteAsync(removed.BlobName, CancellationToken.None);
        return Result.Success();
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

        var file = await storage.OpenReadAsync(location.BlobName, cancellationToken);
        return file is null
            ? Result.Failure<ProductImageContent>(CatalogErrors.ImageNotFound)
            : Result.Success(file);
    }

    /// <summary>Stops one byte past the size limit: enough for the domain to reject it, without unbounded memory.</summary>
    private static async Task<MemoryStream> BufferAsync(Stream source, CancellationToken cancellationToken)
    {
        var buffer = new MemoryStream();
        var chunk = new byte[81920];
        var remaining = ProductImage.MaxSizeInBytes + 1;
        int read;
        while (remaining > 0
               && (read = await source.ReadAsync(chunk.AsMemory(0, (int)Math.Min(chunk.Length, remaining)), cancellationToken)) > 0)
        {
            buffer.Write(chunk, 0, read);
            remaining -= read;
        }

        buffer.Position = 0;
        return buffer;
    }
}
