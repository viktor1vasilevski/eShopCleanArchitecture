using eShopMonolith.Application.Responses.Product;
using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Interfaces;

/// <summary>Knows nothing about products.</summary>
public interface IProductImageStorage
{
    /// <summary>Fails instead of throwing if the storage cannot be reached.</summary>
    Task<Result> UploadAsync(string blobName, Stream content, string contentType, CancellationToken cancellationToken = default);

    Task<ProductImageContent?> OpenReadAsync(string blobName, CancellationToken cancellationToken = default);

    /// <summary>Never throws: a file left behind is harmless, so a failure is only logged.</summary>
    Task DeleteAsync(string blobName, CancellationToken cancellationToken = default);
}
