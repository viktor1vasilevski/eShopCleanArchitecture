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
    private const string ImageUrl = "https://loremflickr.com/800/600/lamp";

    private readonly FakeProductRepository _products = new();
    private readonly FakeImageStorage _storage = new();
    private readonly FakeImageDownloader _downloader = new() { Content = TestImages.Png() };
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly Product _product = Product.Create("Lamp", null, 10m, 1, Category.Create("Lamps", null));

    public ProductImageServiceTests() => _products.Items.Add(_product);

    private ProductImageService CreateService() => new(_products, new ProductImageFiles(_storage), _downloader, _unitOfWork);

    private Task<Result> SetImageAsync(ProductImageService service) =>
        service.SetFromUrlAsync(_product.Id, ImageUrl, FakeProductRepository.ValidToken);

    // ---------------------------------------------------------------- staging (the product form)

    [Fact]
    public async Task Stage_keeps_a_checked_file_under_temp_and_touches_no_product()
    {
        var result = await CreateService().StageAsync(new MemoryStream(TestImages.Png()));

        Assert.True(result.IsSuccess);
        Assert.Equal([$"temp/{result.Value}"], _storage.Files.Keys);
        Assert.Null(_product.Image);
        Assert.Equal(0, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Staging_content_that_is_not_an_image_stores_nothing()
    {
        var result = await CreateService().StageAsync(new MemoryStream("<html>"u8.ToArray()));

        Assert.Equal(DomainErrorCodes.ProductImageFormatNotSupported, result.Error.Code);
        Assert.Empty(_storage.Files);
    }

    [Fact]
    public async Task Staging_a_too_large_file_stores_nothing()
    {
        var result = await CreateService().StageAsync(new MemoryStream(TestImages.Png((int)ProductImage.MaxSizeInBytes + 1)));

        Assert.Equal(DomainErrorCodes.ProductImageTooLarge, result.Error.Code);
        Assert.Empty(_storage.Files);
    }

    [Fact]
    public async Task Staging_with_unreachable_storage_fails()
    {
        _storage.Unavailable = true;

        var result = await CreateService().StageAsync(new MemoryStream(TestImages.Png()));

        Assert.Equal(CatalogErrors.ImageStorageUnavailable, result.Error);
    }

    [Fact]
    public async Task A_staged_file_can_be_read_back_for_the_preview()
    {
        var service = CreateService();
        var staged = await service.StageAsync(new MemoryStream(TestImages.Png()));

        var preview = await service.GetStagedAsync(staged.Value);
        var unknown = await service.GetStagedAsync(Guid.NewGuid());

        Assert.True(preview.IsSuccess);
        Assert.Equal(CatalogErrors.StagedImageNotFound, unknown.Error);
    }

    // ---------------------------------------------------------------- from a URL (MCP)

    [Fact]
    public async Task Set_from_url_downloads_and_stores_the_picture()
    {
        var result = await SetImageAsync(CreateService());

        Assert.True(result.IsSuccess);
        Assert.Equal([ImageUrl], _downloader.Requested);
        Assert.Equal(ProductImage.Png, _product.Image!.ContentType);
        Assert.Equal([_product.Image.BlobName], _storage.Files.Keys);
    }

    [Fact]
    public async Task Replacing_deletes_the_old_file_after_saving()
    {
        var service = CreateService();
        await SetImageAsync(service);
        var first = _product.Image!.BlobName;

        await SetImageAsync(service);

        Assert.NotEqual(first, _product.Image!.BlobName);
        Assert.Equal([_product.Image.BlobName], _storage.Files.Keys);
    }

    [Fact]
    public async Task A_failed_save_deletes_the_new_file_and_keeps_the_old_one()
    {
        var service = CreateService();
        await SetImageAsync(service);
        var first = _product.Image!.BlobName;
        _unitOfWork.NextResult = Result.Failure(CommonErrors.ConcurrencyConflict);

        var result = await SetImageAsync(service);

        Assert.Equal(CommonErrors.ConcurrencyConflict, result.Error);
        Assert.Equal([first], _storage.Files.Keys);
    }

    [Fact]
    public async Task Unreachable_storage_leaves_the_product_unchanged()
    {
        _storage.Unavailable = true;

        var result = await SetImageAsync(CreateService());

        Assert.Equal(CatalogErrors.ImageStorageUnavailable, result.Error);
        Assert.Null(_product.Image);
        Assert.Equal(0, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Set_from_url_with_a_bad_token_does_not_even_download()
    {
        var result = await CreateService().SetFromUrlAsync(_product.Id, ImageUrl, ConcurrencyTokens.Invalid);

        Assert.Equal(CommonErrors.ConcurrencyConflict, result.Error);
        Assert.Empty(_downloader.Requested);
    }

    [Fact]
    public async Task A_failed_download_changes_nothing()
    {
        _downloader.Failure = CatalogErrors.ImageUrlNotAllowed("Not allowed.");

        var result = await CreateService().SetFromUrlAsync(_product.Id, "https://example.com/a.png", FakeProductRepository.ValidToken);

        Assert.Equal("ProductImage.UrlNotAllowed", result.Error.Code);
        Assert.Null(_product.Image);
        Assert.Empty(_storage.Files);
        Assert.Equal(0, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task A_download_that_is_not_an_image_is_refused()
    {
        _downloader.Content = "<html>not a picture</html>"u8.ToArray();

        var result = await SetImageAsync(CreateService());

        Assert.Equal(DomainErrorCodes.ProductImageFormatNotSupported, result.Error.Code);
        Assert.Empty(_storage.Files);
    }

    [Fact]
    public async Task Set_from_url_for_an_unknown_product_is_not_found_and_downloads_nothing()
    {
        var result = await CreateService().SetFromUrlAsync(Guid.NewGuid(), ImageUrl, FakeProductRepository.ValidToken);

        Assert.Equal(CatalogErrors.ProductNotFound, result.Error);
        Assert.Empty(_downloader.Requested);
    }

    [Fact]
    public async Task Remove_clears_the_image_and_deletes_the_file()
    {
        var service = CreateService();
        await SetImageAsync(service);

        var result = await service.RemoveAsync(_product.Id, FakeProductRepository.ValidToken);

        Assert.True(result.IsSuccess);
        Assert.Null(_product.Image);
        Assert.Empty(_storage.Files);
    }

    [Fact]
    public async Task A_token_that_cannot_be_read_refuses_remove_without_touching_anything()
    {
        var service = CreateService();
        await SetImageAsync(service);
        var image = _product.Image;
        var saves = _unitOfWork.SaveCount;

        var remove = await service.RemoveAsync(_product.Id, ConcurrencyTokens.Invalid);

        Assert.Equal(CommonErrors.ConcurrencyConflict, remove.Error);
        Assert.Same(image, _product.Image);
        Assert.Equal([image!.BlobName], _storage.Files.Keys);
        Assert.Equal(saves, _unitOfWork.SaveCount);
    }

    // ---------------------------------------------------------------- serving

    [Fact]
    public async Task Hidden_products_image_is_only_served_when_hidden_ones_are_included()
    {
        var service = CreateService();
        await SetImageAsync(service);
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
