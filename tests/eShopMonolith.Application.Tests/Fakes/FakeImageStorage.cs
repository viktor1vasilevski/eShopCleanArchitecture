using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Responses.Product;
using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Tests.Fakes;

/// <summary>Keeps "files" in a dictionary. <see cref="Unavailable"/> simulates an unreachable storage.</summary>
internal sealed class FakeImageStorage : IProductImageStorage
{
    public Dictionary<string, byte[]> Files { get; } = [];

    public bool Unavailable { get; set; }

    public async Task<Result> UploadAsync(string blobName, Stream content, string contentType, CancellationToken cancellationToken = default)
    {
        if (Unavailable)
            return Result.Failure(CatalogErrors.ImageStorageUnavailable);

        using var copy = new MemoryStream();
        await content.CopyToAsync(copy, cancellationToken);
        Files[blobName] = copy.ToArray();
        return Result.Success();
    }

    public Task<ProductImageContent?> OpenReadAsync(string blobName, CancellationToken cancellationToken = default) =>
        Task.FromResult(Files.TryGetValue(blobName, out var bytes)
            ? new ProductImageContent(new MemoryStream(bytes), "image/png")
            : null);

    public Task DeleteAsync(string blobName, CancellationToken cancellationToken = default)
    {
        Files.Remove(blobName);
        return Task.CompletedTask;
    }
}
