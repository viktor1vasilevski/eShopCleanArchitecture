using Azure;
using Azure.Storage.Blobs.Models;
using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Responses.Product;
using eShopMonolith.Application.Responses.Shared;
using Microsoft.Extensions.Logging;

namespace eShopMonolith.Infrastructure.Storage;

/// <summary>Product images in one private Blob Storage container.</summary>
internal sealed partial class BlobProductImageStorage(
    ProductImageContainer container,
    ILogger<BlobProductImageStorage> logger) : IProductImageStorage
{
    public async Task<Result> UploadAsync(string blobName, Stream content, string contentType, CancellationToken cancellationToken = default)
    {
        try
        {
            var client = await container.GetClientAsync(cancellationToken);
            await client.GetBlobClient(blobName).UploadAsync(content, new BlobUploadOptions
            {
                HttpHeaders = new BlobHttpHeaders { ContentType = contentType },
                // Blob names are never reused, so an existing blob means something is wrong: do not overwrite it.
                Conditions = new BlobRequestConditions { IfNoneMatch = ETag.All },
            }, cancellationToken);
            return Result.Success();
        }
        catch (Exception ex) when (ex is RequestFailedException or AggregateException or HttpRequestException)
        {
            LogUploadFailed(ex, blobName);
            return Result.Failure(CatalogErrors.ImageStorageUnavailable);
        }
    }

    public async Task<ProductImageContent?> OpenReadAsync(string blobName, CancellationToken cancellationToken = default)
    {
        try
        {
            var client = await container.GetClientAsync(cancellationToken);
            var download = await client.GetBlobClient(blobName).DownloadStreamingAsync(cancellationToken: cancellationToken);
            return new ProductImageContent(download.Value.Content, download.Value.Details.ContentType);
        }
        catch (RequestFailedException ex) when (ex.Status == 404)
        {
            return null;
        }
    }

    public async Task DeleteAsync(string blobName, CancellationToken cancellationToken = default)
    {
        try
        {
            var client = await container.GetClientAsync(cancellationToken);
            await client.GetBlobClient(blobName).DeleteIfExistsAsync(cancellationToken: cancellationToken);
        }
        catch (Exception ex) when (ex is RequestFailedException or AggregateException or HttpRequestException)
        {
            LogDeleteFailed(ex, blobName);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Uploading image blob {BlobName} failed.")]
    private partial void LogUploadFailed(Exception exception, string blobName);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Deleting image blob {BlobName} failed; it is left behind as an unused file.")]
    private partial void LogDeleteFailed(Exception exception, string blobName);
}
