using eShopMonolith.Domain.Exceptions;
using eShopMonolith.Domain.Primitives;

namespace eShopMonolith.Domain.ValueObjects;

/// <summary>
/// Describes a product's image file in blob storage. The file itself is not part of the domain;
/// this only records where it is and what it is. A new upload always gets a new <see cref="ImageId"/>
/// (and so a new blob name and URL), which makes cached copies safe to keep forever.
/// </summary>
public sealed class ProductImage : ValueObject
{
    public const long MaxSizeInBytes = 2 * 1024 * 1024;
    public const int BlobNameMaxLength = 200;
    public const int ContentTypeMaxLength = 50;

    public const string Jpeg = "image/jpeg";
    public const string Png = "image/png";
    public const string WebP = "image/webp";

    /// <summary>Allowed content types and the file extension used for each.</summary>
    public static readonly IReadOnlyDictionary<string, string> ExtensionsByContentType = new Dictionary<string, string>
    {
        [Jpeg] = ".jpg",
        [Png] = ".png",
        [WebP] = ".webp",
    };

    /// <summary>
    /// Identifies this upload (part of the blob name and the URL). Not called <c>Id</c>, because EF Core would take
    /// a property named <c>Id</c> as the key of the owned type.
    /// </summary>
    public Guid ImageId { get; }
    public string BlobName { get; }
    public string ContentType { get; }
    public long SizeInBytes { get; }

    // Also used by EF Core when loading from the database (binds parameters to properties by name).
    private ProductImage(Guid imageId, string blobName, string contentType, long sizeInBytes)
    {
        ImageId = imageId;
        BlobName = blobName;
        ContentType = contentType;
        SizeInBytes = sizeInBytes;
    }

    /// <summary>Creates the description of a new image for <paramref name="productId"/>, with a generated blob name.</summary>
    public static ProductImage Create(Guid productId, string contentType, long sizeInBytes)
    {
        if (productId == Guid.Empty)
            throw new DomainException(DomainErrorCodes.ProductImageProductRequired, "Product is required.");
        if (!ExtensionsByContentType.TryGetValue(contentType, out var extension))
            throw new DomainException(DomainErrorCodes.ProductImageFormatNotSupported, "Only JPEG, PNG and WebP images are supported.");
        if (sizeInBytes <= 0)
            throw new DomainException(DomainErrorCodes.ProductImageEmpty, "The image file is empty.");
        if (sizeInBytes > MaxSizeInBytes)
            throw new DomainException(DomainErrorCodes.ProductImageTooLarge, $"The image cannot be larger than {MaxSizeInBytes / 1024 / 1024} MB.");

        var imageId = Guid.CreateVersion7();
        return new ProductImage(imageId, $"products/{productId}/{imageId}{extension}", contentType, sizeInBytes);
    }

    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return ImageId;
        yield return BlobName;
        yield return ContentType;
        yield return SizeInBytes;
    }

    public override string ToString() => BlobName;
}
