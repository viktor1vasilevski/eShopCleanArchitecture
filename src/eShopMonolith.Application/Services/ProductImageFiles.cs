using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Helpers;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Responses.Product;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.ValueObjects;

namespace eShopMonolith.Application.Services;

/// <summary>
/// The file side of product images, shared by the product form and the MCP tools. Every file is checked by its bytes
/// before it is stored. The database and the blob store cannot share a transaction, so a new file is always written
/// before the save and an old one deleted after it: the database never points to a missing file
/// (docs/adr/0016-staged-image-uploads.md).
/// </summary>
internal sealed class ProductImageFiles(IProductImageStorage storage)
{
    /// <summary>
    /// Files chosen on the form wait here until a product is saved with them. Storage deletes the ones never used: the
    /// lifecycle rule in infra/main.bicep matches this prefix.
    /// </summary>
    public const string StagingPrefix = "temp/";

    /// <summary>Used when the bytes are not a supported image, so the domain rejects it with its own message.</summary>
    private const string UnknownContentType = "application/octet-stream";

    /// <summary>The name is built here from the id alone, so a form can never point at another file.</summary>
    public static string StagedName(Guid stagedImageId) => $"{StagingPrefix}{stagedImageId}";

    public async Task<Result<Guid>> StageAsync(Stream content, CancellationToken cancellationToken)
    {
        await using var file = await ReadAsync(content, cancellationToken);
        var contentType = Detect(file);
        var allowed = DomainResult.Try(() => ProductImage.EnsureAllowed(contentType, file.Length));
        if (allowed.IsFailure)
            return Result.Failure<Guid>(allowed.Error);

        var stagedImageId = Guid.CreateVersion7();
        var uploaded = await storage.UploadAsync(StagedName(stagedImageId), file, contentType, cancellationToken);
        return uploaded.IsSuccess ? Result.Success(stagedImageId) : Result.Failure<Guid>(uploaded.Error);
    }

    /// <summary>Writes the product's new image file; the caller sets it on the product and saves.</summary>
    public async Task<Result<ProductImage>> StoreAsync(Guid productId, Stream content, CancellationToken cancellationToken)
    {
        await using var file = await ReadAsync(content, cancellationToken);
        var contentType = Detect(file);

        // The real length, not the one the client claimed.
        var created = DomainResult.Try(() => ProductImage.Create(productId, contentType, file.Length));
        if (created.IsFailure)
            return created;

        var uploaded = await storage.UploadAsync(created.Value.BlobName, file, contentType, cancellationToken);
        return uploaded.IsSuccess ? created : Result.Failure<ProductImage>(uploaded.Error);
    }

    /// <summary>The staged file is checked again: it was chosen by an id from a form.</summary>
    public async Task<Result<ProductImage>> StoreStagedAsync(Guid productId, Guid stagedImageId, CancellationToken cancellationToken)
    {
        var staged = await storage.OpenReadAsync(StagedName(stagedImageId), cancellationToken);
        if (staged is null)
            return Result.Failure<ProductImage>(CatalogErrors.StagedImageNotFound);

        await using var content = staged.Content;
        return await StoreAsync(productId, content, cancellationToken);
    }

    public Task<ProductImageContent?> OpenAsync(string blobName, CancellationToken cancellationToken) =>
        storage.OpenReadAsync(blobName, cancellationToken);

    /// <summary>
    /// After a save: if it failed, the new file goes (the product still points to the old one) and a staged file stays
    /// for another try; if it succeeded, the replaced file and the staged one go.
    /// </summary>
    public async Task CleanUpAsync(Result saved, ProductImage? added, ProductImage? replaced, Guid? stagedImageId = null)
    {
        if (saved.IsFailure)
        {
            if (added is not null)
                await storage.DeleteAsync(added.BlobName, CancellationToken.None);
            return;
        }

        if (replaced is not null)
            await storage.DeleteAsync(replaced.BlobName, CancellationToken.None);
        if (stagedImageId is { } staged)
            await storage.DeleteAsync(StagedName(staged), CancellationToken.None);
    }

    private static string Detect(MemoryStream file)
    {
        var contentType = ImageFormatDetector.Detect(file.GetBuffer().AsSpan(0, (int)Math.Min(file.Length, ImageFormatDetector.HeaderLength)))
            ?? UnknownContentType;
        file.Position = 0;
        return contentType;
    }

    /// <summary>Stops one byte past the size limit: enough for the domain to reject it, without unbounded memory.</summary>
    private static async Task<MemoryStream> ReadAsync(Stream source, CancellationToken cancellationToken)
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
