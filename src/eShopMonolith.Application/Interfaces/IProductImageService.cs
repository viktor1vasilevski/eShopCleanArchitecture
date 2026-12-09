using eShopMonolith.Application.Responses.Product;
using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Interfaces;

/// <summary>A product's image: upload, download from a URL, replace, remove and read it.</summary>
/// <remarks>
/// <c>concurrencyToken</c> (where a method has one): the product's token as it was read (<c>GetProduct</c>).
/// If the product was saved since, the change is refused (<c>Common.ConcurrencyConflict</c>) and nothing changes.
/// <c>null</c> skips the check – the admin's image form, which only ever adds or removes the picture it shows.
/// </remarks>
public interface IProductImageService
{
    /// <summary>
    /// Sets or replaces the product's image. The type is detected from the bytes; the previous file is deleted after
    /// the change is saved. The caller owns (and disposes) <paramref name="content"/>.
    /// </summary>
    Task<Result> UploadAsync(Guid productId, Stream content, string? concurrencyToken, CancellationToken cancellationToken = default);

    /// <summary>
    /// Downloads the picture at <paramref name="imageUrl"/> (<see cref="IProductImageDownloader"/>: allowed hosts only)
    /// and then does exactly what <see cref="UploadAsync"/> does with it. Any failure changes nothing.
    /// </summary>
    Task<Result> SetFromUrlAsync(Guid productId, string imageUrl, string concurrencyToken, CancellationToken cancellationToken = default);

    /// <summary>Removes the product's image and deletes its file.</summary>
    Task<Result> RemoveAsync(Guid productId, string? concurrencyToken, CancellationToken cancellationToken = default);

    /// <summary>
    /// Opens the product's current image. Fails with "not found" if <paramref name="imageId"/> is not the current
    /// image, or if the product is hidden and <paramref name="includeHidden"/> is <c>false</c>.
    /// </summary>
    Task<Result<ProductImageContent>> GetAsync(Guid productId, Guid imageId, bool includeHidden, CancellationToken cancellationToken = default);
}
