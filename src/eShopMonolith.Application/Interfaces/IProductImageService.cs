using eShopMonolith.Application.Responses.Product;
using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Interfaces;

/// <remarks>
/// <c>concurrencyToken</c> (where a method has one): the product's token as it was read (<c>GetProduct</c>).
/// If the product was saved since, the change is refused (<c>Common.ConcurrencyConflict</c>) and nothing changes.
/// The product form changes its image with <see cref="IProductService"/> instead, in the same save as the data.
/// </remarks>
public interface IProductImageService
{
    /// <summary>
    /// Keeps a file for a product form that is not saved yet, after the same checks as any image. Returns the id the
    /// form sends with Save. The caller disposes <paramref name="content"/>.
    /// </summary>
    Task<Result<Guid>> StageAsync(Stream content, CancellationToken cancellationToken = default);

    /// <summary>The staged file, for the form's preview.</summary>
    Task<Result<ProductImageContent>> GetStagedAsync(Guid stagedImageId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Downloads from allowed hosts only; the type is detected from the bytes and the old file deleted once the change
    /// is saved. A failure changes nothing.
    /// </summary>
    Task<Result> SetFromUrlAsync(Guid productId, string imageUrl, string concurrencyToken, CancellationToken cancellationToken = default);

    Task<Result> RemoveAsync(Guid productId, string concurrencyToken, CancellationToken cancellationToken = default);

    /// <summary>"Not found" for an old <paramref name="imageId"/>, or a hidden product unless <paramref name="includeHidden"/>.</summary>
    Task<Result<ProductImageContent>> GetAsync(Guid productId, Guid imageId, bool includeHidden, CancellationToken cancellationToken = default);
}
