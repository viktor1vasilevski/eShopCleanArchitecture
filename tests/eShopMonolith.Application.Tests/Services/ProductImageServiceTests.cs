using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Application.Services;
using eShopMonolith.Application.Tests.Fakes;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Exceptions;
using eShopMonolith.Domain.ValueObjects;

namespace eShopMonolith.Application.Tests.Services;

public sealed class ProductImageServiceTests
{
    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private readonly FakeRepository<Product> _products = new();
    private readonly FakeImageStorage _storage = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly Product _product = Product.Create("Lamp", null, 10m, 1, Category.Create("Lamps", null));

    public ProductImageServiceTests() => _products.Items.Add(_product);

    private ProductImageService CreateService() => new(_products, _storage, _unitOfWork);

    private static MemoryStream Png(int size = 64)
    {
        var bytes = new byte[size];
        PngSignature.CopyTo(bytes, 0);
        return new MemoryStream(bytes);
    }

    [Fact]
    public async Task Upload_stores_the_file_and_sets_the_image()
    {
        var result = await CreateService().UploadAsync(_product.Id, Png());

        Assert.True(result.IsSuccess);
        Assert.Equal(ProductImage.Png, _product.Image!.ContentType);
        Assert.Equal([_product.Image.BlobName], _storage.Files.Keys);
    }

    [Fact]
    public async Task Replacing_deletes_the_old_file_after_saving()
    {
        var service = CreateService();
        await service.UploadAsync(_product.Id, Png());
        var first = _product.Image!.BlobName;

        await service.UploadAsync(_product.Id, Png());

        Assert.NotEqual(first, _product.Image!.BlobName);
        Assert.Equal([_product.Image.BlobName], _storage.Files.Keys);
    }

    [Fact]
    public async Task A_failed_save_deletes_the_new_file_and_keeps_the_old_one()
    {
        var service = CreateService();
        await service.UploadAsync(_product.Id, Png());
        var first = _product.Image!.BlobName;
        _unitOfWork.NextResult = Result.Failure(CommonErrors.ConcurrencyConflict);

        var result = await service.UploadAsync(_product.Id, Png());

        Assert.Equal(CommonErrors.ConcurrencyConflict, result.Error);
        Assert.Equal([first], _storage.Files.Keys);
    }

    [Fact]
    public async Task Content_that_is_not_an_image_is_rejected_without_storing_anything()
    {
        var result = await CreateService().UploadAsync(_product.Id, new MemoryStream("<html>"u8.ToArray()));

        Assert.Equal(DomainErrorCodes.ProductImageFormatNotSupported, result.Error.Code);
        Assert.Empty(_storage.Files);
        Assert.Null(_product.Image);
    }

    [Fact]
    public async Task Too_large_file_is_rejected()
    {
        var result = await CreateService().UploadAsync(_product.Id, Png((int)ProductImage.MaxSizeInBytes + 1));

        Assert.Equal(DomainErrorCodes.ProductImageTooLarge, result.Error.Code);
        Assert.Empty(_storage.Files);
    }

    [Fact]
    public async Task Unreachable_storage_leaves_the_product_unchanged()
    {
        _storage.Unavailable = true;

        var result = await CreateService().UploadAsync(_product.Id, Png());

        Assert.Equal(CatalogErrors.ImageStorageUnavailable, result.Error);
        Assert.Null(_product.Image);
        Assert.Equal(0, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Remove_clears_the_image_and_deletes_the_file()
    {
        var service = CreateService();
        await service.UploadAsync(_product.Id, Png());

        var result = await service.RemoveAsync(_product.Id);

        Assert.True(result.IsSuccess);
        Assert.Null(_product.Image);
        Assert.Empty(_storage.Files);
    }

    [Fact]
    public async Task Hidden_products_image_is_only_served_when_hidden_ones_are_included()
    {
        var service = CreateService();
        await service.UploadAsync(_product.Id, Png());
        _product.Deactivate();
        var imageId = _product.Image!.ImageId;

        var forCustomer = await service.GetAsync(_product.Id, imageId, includeHidden: false);
        var forAdmin = await service.GetAsync(_product.Id, imageId, includeHidden: true);

        Assert.Equal(CatalogErrors.ImageNotFound, forCustomer.Error);
        Assert.True(forAdmin.IsSuccess);
    }

    [Fact]
    public async Task An_old_image_id_is_not_found()
    {
        var result = await CreateService().GetAsync(_product.Id, Guid.NewGuid(), includeHidden: true);

        Assert.Equal(CatalogErrors.ImageNotFound, result.Error);
    }
}
