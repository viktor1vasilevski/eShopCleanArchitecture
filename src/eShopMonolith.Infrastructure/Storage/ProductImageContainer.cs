using Azure.Storage.Blobs;
using eShopMonolith.Infrastructure.Options;
using Microsoft.Extensions.Options;

namespace eShopMonolith.Infrastructure.Storage;

/// <summary>
/// The product image container. It is created on first use, so the app starts even when the storage is not
/// reachable yet – e.g. locally before Azurite is started.
/// </summary>
internal sealed class ProductImageContainer(BlobServiceClient serviceClient, IOptions<BlobStorageOptions> options)
{
    private volatile bool _ensured;

    public BlobContainerClient Client { get; } = serviceClient.GetBlobContainerClient(options.Value.ContainerName);

    public async ValueTask<BlobContainerClient> GetClientAsync(CancellationToken cancellationToken)
    {
        if (!_ensured)
        {
            // Private: no anonymous access. Images are served by the app.
            await Client.CreateIfNotExistsAsync(cancellationToken: cancellationToken);
            _ensured = true;
        }

        return Client;
    }
}
