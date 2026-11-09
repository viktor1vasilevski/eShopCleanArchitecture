using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Exceptions;
using eShopMonolith.Domain.ValueObjects;

namespace eShopMonolith.Domain.Tests.ValueObjects;

public sealed class ProductImageTests
{
    private static readonly Guid ProductId = Guid.CreateVersion7();

    [Theory]
    [InlineData(ProductImage.Jpeg, ".jpg")]
    [InlineData(ProductImage.Png, ".png")]
    [InlineData(ProductImage.WebP, ".webp")]
    public void Blob_name_is_generated_from_the_product_and_a_new_image_id(string contentType, string extension)
    {
        var image = ProductImage.Create(ProductId, contentType, 1024);

        Assert.Equal($"products/{ProductId}/{image.ImageId}{extension}", image.BlobName);
        Assert.Equal(7, image.ImageId.Version);
    }

    [Fact]
    public void Every_upload_gets_a_new_name()
    {
        var first = ProductImage.Create(ProductId, ProductImage.Png, 1024);
        var second = ProductImage.Create(ProductId, ProductImage.Png, 1024);

        Assert.NotEqual(first.BlobName, second.BlobName);
    }

    [Theory]
    [InlineData("image/gif", 10, DomainErrorCodes.ProductImageFormatNotSupported)]
    [InlineData("application/octet-stream", 10, DomainErrorCodes.ProductImageFormatNotSupported)]
    [InlineData(ProductImage.Png, 0, DomainErrorCodes.ProductImageEmpty)]
    [InlineData(ProductImage.Png, ProductImage.MaxSizeInBytes + 1, DomainErrorCodes.ProductImageTooLarge)]
    public void Invalid_files_are_rejected(string contentType, long size, string expectedCode)
    {
        var exception = Assert.Throws<DomainException>(() => ProductImage.Create(ProductId, contentType, size));

        Assert.Equal(expectedCode, exception.Code);
    }

    [Fact]
    public void Exactly_the_maximum_size_is_allowed()
    {
        var image = ProductImage.Create(ProductId, ProductImage.Png, ProductImage.MaxSizeInBytes);

        Assert.Equal(ProductImage.MaxSizeInBytes, image.SizeInBytes);
    }

    [Fact]
    public void A_product_is_required()
    {
        var exception = Assert.Throws<DomainException>(() => ProductImage.Create(Guid.Empty, ProductImage.Png, 10));

        Assert.Equal(DomainErrorCodes.ProductImageProductRequired, exception.Code);
    }
}

public sealed class ProductImageOnProductTests
{
    private static Product NewProduct() => Product.Create("Lamp", null, 10m, 1, Category.Create("Lamps", null));

    [Fact]
    public void A_new_product_has_no_image()
    {
        Assert.False(NewProduct().HasImage);
    }

    [Fact]
    public void Set_image_returns_the_previous_one()
    {
        var product = NewProduct();
        var first = ProductImage.Create(product.Id, ProductImage.Png, 10);
        var second = ProductImage.Create(product.Id, ProductImage.Jpeg, 10);

        Assert.Null(product.SetImage(first));
        Assert.Same(first, product.SetImage(second));
        Assert.Same(second, product.Image);
    }

    [Fact]
    public void Remove_image_returns_the_removed_one()
    {
        var product = NewProduct();
        var image = ProductImage.Create(product.Id, ProductImage.Png, 10);
        product.SetImage(image);

        Assert.Same(image, product.RemoveImage());
        Assert.False(product.HasImage);
        Assert.Null(product.RemoveImage());
    }
}
