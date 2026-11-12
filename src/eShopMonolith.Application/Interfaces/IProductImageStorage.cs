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
