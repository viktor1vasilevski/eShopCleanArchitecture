using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Exceptions;
using eShopMonolith.Domain.ValueObjects;

namespace eShopMonolith.Application.Constants;

public static class CatalogErrors
{
    public static readonly Error CategoryNotFound = new("Category.NotFound", "The category was not found.");
    public static readonly Error ProductNotFound = new("Product.NotFound", "The product was not found.");
    public static readonly Error ImageNotFound = new("ProductImage.NotFound", "The image was not found.");

    public static readonly Error StagedImageNotFound = new(
        "ProductImage.StagedNotFound", "The chosen image is no longer available. Please choose it again.");

    public static readonly Error ImageStorageUnavailable = new(
        "ProductImage.StorageUnavailable", "The image could not be stored right now. Please try again later.");

    // Downloading an image from a URL. The messages are for the MCP client: they say what to change.
    public static Error ImageUrlNotAllowed(string reason) => new("ProductImage.UrlNotAllowed", reason);

    public static Error ImageDownloadFailed(string reason) => new("ProductImage.DownloadFailed", reason);

    /// <summary>The same code and message as the domain's rule, so an upload and a download say the same thing.</summary>
    public static readonly Error ImageTooLarge = new(
        DomainErrorCodes.ProductImageTooLarge,
        $"The image cannot be larger than {ProductImage.MaxSizeInBytes / 1024 / 1024} MB.");

    public static readonly Error CategoryHasProducts = new(
        "Category.HasProducts", "The category still has products. Move them to another category first.");

    public static Error CategoryNameTaken(string name) =>
        new("Category.NameTaken", $"A category named '{name}' already exists.");
}
