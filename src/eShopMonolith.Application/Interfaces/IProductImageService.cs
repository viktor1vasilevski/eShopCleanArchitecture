using eShopMonolith.Application.Responses.Product;
using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Interfaces;

/// <remarks>
/// <c>concurrencyToken</c> (where a method has one): the product's token as it was read (<c>GetProduct</c>).
/// If the product was saved since, the change is refused (<c>Common.ConcurrencyConflict</c>) and nothing changes.
/// <c>null</c> skips the check – the admin's image form, which only ever adds or removes the picture it shows.
/// </remarks>
public interface IProductImageService
{
    /// <summary>
    /// The type is detected from the bytes; the old file is deleted once the change is saved. The caller disposes
    /// <paramref name="content"/>.
    /// </summary>
    Task<Result> UploadAsync(Guid productId, Stream content, string? concurrencyToken, CancellationToken cancellationToken = default);

    /// <summary>Downloads from allowed hosts only, then the same as <see cref="UploadAsync"/>. A failure changes nothing.</summary>
    Task<Result> SetFromUrlAsync(Guid productId, string imageUrl, string concurrencyToken, CancellationToken cancellationToken = default);

    Task<Result> RemoveAsync(Guid productId, string? concurrencyToken, CancellationToken cancellationToken = default);

    /// <summary>"Not found" for an old <paramref name="imageId"/>, or a hidden product unless <paramref name="includeHidden"/>.</summary>
    Task<Result<ProductImageContent>> GetAsync(Guid productId, Guid imageId, bool includeHidden, CancellationToken cancellationToken = default);
}
