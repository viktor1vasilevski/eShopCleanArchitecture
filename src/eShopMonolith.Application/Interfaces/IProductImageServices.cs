using eShopMonolith.Application.Responses.Product;
using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Interfaces;

/// <summary>Stores product image files (Blob Storage in Infrastructure). Knows nothing about products.</summary>
public interface IProductImageStorage
{
    /// <summary>Uploads a file. Fails (instead of throwing) if the storage cannot be reached.</summary>
    Task<Result> UploadAsync(string blobName, Stream content, string contentType, CancellationToken cancellationToken = default);

    /// <summary>Opens a file for reading, or returns <c>null</c> if it does not exist.</summary>
    Task<ProductImageContent?> OpenReadAsync(string blobName, CancellationToken cancellationToken = default);

    /// <summary>Deletes a file if it exists. Never throws: a file left behind is harmless, so a failure is only logged.</summary>
    Task DeleteAsync(string blobName, CancellationToken cancellationToken = default);
}

/// <summary>A product's image: upload, replace, remove and read it.</summary>
public interface IProductImageService
{
    /// <summary>
    /// Sets or replaces the product's image. The type is detected from the bytes; the previous file is deleted after
    /// the change is saved. The caller owns (and disposes) <paramref name="content"/>.
    /// </summary>
    Task<Result> UploadAsync(Guid productId, Stream content, CancellationToken cancellationToken = default);

    /// <summary>Removes the product's image and deletes its file.</summary>
    Task<Result> RemoveAsync(Guid productId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Opens the product's current image. Fails with "not found" if <paramref name="imageId"/> is not the current
    /// image, or if the product is hidden and <paramref name="includeHidden"/> is <c>false</c>.
    /// </summary>
    Task<Result<ProductImageContent>> GetAsync(Guid productId, Guid imageId, bool includeHidden, CancellationToken cancellationToken = default);
}
