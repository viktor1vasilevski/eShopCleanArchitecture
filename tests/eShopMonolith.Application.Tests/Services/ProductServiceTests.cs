using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Requests.Product;
using eShopMonolith.Application.Responses.Product;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Application.Services;
using eShopMonolith.Application.Tests.Fakes;
using eShopMonolith.Application.Validations.Product;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Exceptions;

namespace eShopMonolith.Application.Tests.Services;

public sealed class ProductServiceTests
{
    private readonly FakeProductRepository _products = new();
    private readonly FakeRepository<Category> _categories = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly FakeImageStorage _storage = new();
    private readonly Category _lamps = Category.Create("Lamps", null);

    public ProductServiceTests() => _categories.Items.Add(_lamps);

    private ProductService CreateService(bool validate = true) => new(_products, _categories, new ProductImageFiles(_storage), _unitOfWork,
        TestValidation.Use(new CreateProductRequestValidator(), validate), TestValidation.Use(new UpdateProductRequestValidator(), validate),
        TestValidation.Use(new AddStockRequestValidator(), validate));

    /// <summary>What the form's script does as soon as a file is chosen.</summary>
    private async Task<Guid> StageAsync(byte[]? content = null) =>
        (await new ProductImageFiles(_storage).StageAsync(new MemoryStream(content ?? TestImages.Png()), CancellationToken.None)).Value;

    private IEnumerable<string> ProductFiles => _storage.Files.Keys.Where(name => name.StartsWith("products/", StringComparison.Ordinal));

    private Product AddProduct()
    {
        var product = Product.Create("Desk lamp", null, 10m, 1, _lamps);
        _products.Items.Add(product);
        return product;
    }

    private static UpdateProductRequest Update(Guid categoryId, string token = FakeProductRepository.ValidToken, decimal price = 12m) =>
        new("Desk lamp", null, price, 3, categoryId, token);

    [Fact]
    public async Task Create_puts_the_product_in_the_loaded_category()
    {
        var result = await CreateService().CreateAsync(new CreateProductRequest("Desk lamp", null, 10m, 1, _lamps.Id));

        Assert.True(result.IsSuccess);
        var product = Assert.Single(_products.Items);
        Assert.Same(_lamps, product.Category);
        Assert.Equal(1, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Create_in_a_missing_category_fails()
    {
        var result = await CreateService().CreateAsync(new CreateProductRequest("Desk lamp", null, 10m, 1, Guid.NewGuid()));

        Assert.Equal(CatalogErrors.CategoryNotFound, result.Error);
        Assert.Empty(_products.Items);
    }

    [Fact]
    public async Task Create_with_an_invalid_price_returns_the_domain_error()
    {
        var result = await CreateService(validate: false).CreateAsync(new CreateProductRequest("Desk lamp", null, 9.999m, 1, _lamps.Id));

        Assert.Equal(DomainErrorCodes.PriceTooManyDecimals, result.Error.Code);
        Assert.Equal(0, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Create_checks_the_request_before_it_loads_anything()
    {
        var result = await CreateService().CreateAsync(new CreateProductRequest(" ", null, 9.999m, 1, Guid.NewGuid()));

        TestValidation.AssertInvalid(result, nameof(CreateProductRequest.Name));
        TestValidation.AssertInvalid(result, nameof(CreateProductRequest.Price));
        Assert.Empty(_products.Items);
        Assert.Equal(0, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Update_checks_the_request_and_changes_nothing()
    {
        var product = AddProduct();

        var result = await CreateService().UpdateAsync(product.Id, Update(_lamps.Id, price: 0m));

        TestValidation.AssertInvalid(result, nameof(UpdateProductRequest.Price));
        Assert.Equal(10m, product.Price.Value);
        Assert.Equal(0, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Update_with_an_unreadable_token_is_a_concurrency_conflict()
    {
        var product = AddProduct();

        var result = await CreateService().UpdateAsync(product.Id, Update(_lamps.Id, token: "not base64!"));

        Assert.Equal(CommonErrors.ConcurrencyConflict, result.Error);
        Assert.Equal(10m, product.Price.Value);
    }

    [Fact]
    public async Task Update_to_a_missing_category_fails_and_changes_nothing()
    {
        var product = AddProduct();

        var result = await CreateService().UpdateAsync(product.Id, Update(Guid.NewGuid()));

        Assert.Equal(CatalogErrors.CategoryNotFound, result.Error);
        Assert.Equal(10m, product.Price.Value);
    }

    [Fact]
    public async Task Update_can_move_the_product_to_another_category()
    {
        var product = AddProduct();
        var desks = Category.Create("Desks", null);
        _categories.Items.Add(desks);

        var result = await CreateService().UpdateAsync(product.Id, Update(desks.Id));

        Assert.True(result.IsSuccess);
        Assert.Same(desks, product.Category);
        Assert.Equal(12m, product.Price.Value);
    }

    // ---------------------------------------------------------------- adding stock

    [Fact]
    public async Task Added_stock_goes_on_top_of_what_is_there()
    {
        var product = AddProduct();

        var result = await CreateService().AddStockAsync(product.Id, new AddStockRequest(20));

        Assert.Equal(new StockAddedResponse("Desk lamp", 21), result.Value);
        Assert.Equal(21, product.Stock.Value);
        Assert.True(Assert.Single(_unitOfWork.Transactions).Committed);
        Assert.Equal(1, _unitOfWork.SaveCount);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(AddStockRequest.MaxQuantity + 1)]
    public async Task A_quantity_outside_the_limits_adds_nothing(int quantity)
    {
        var product = AddProduct();

        var result = await CreateService().AddStockAsync(product.Id, new AddStockRequest(quantity));

        TestValidation.AssertInvalid(result, nameof(AddStockRequest.Quantity));
        Assert.Equal(1, product.Stock.Value);
        Assert.Empty(_unitOfWork.Transactions);
    }

    [Fact]
    public async Task Adding_stock_to_a_missing_product_fails()
    {
        var result = await CreateService().AddStockAsync(Guid.NewGuid(), new AddStockRequest(20));

        Assert.Equal(CatalogErrors.ProductNotFound, result.Error);
        Assert.Equal(0, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Adding_more_than_the_stock_can_hold_returns_the_domain_error()
    {
        var product = AddProduct();
        product.SetStock(int.MaxValue);

        var result = await CreateService().AddStockAsync(product.Id, new AddStockRequest(1));

        Assert.Equal(DomainErrorCodes.StockTooLarge, result.Error.Code);
        Assert.Equal(0, _unitOfWork.SaveCount);
    }

    // ---------------------------------------------------------------- the image, in the same save

    [Fact]
    public async Task Create_with_a_staged_image_saves_both_at_once_and_deletes_the_staged_file()
    {
        var staged = await StageAsync();

        var result = await CreateService().CreateAsync(new CreateProductRequest("Desk lamp", null, 10m, 1, _lamps.Id, staged));

        Assert.True(result.IsSuccess);
        var product = Assert.Single(_products.Items);
        Assert.Equal(1, _unitOfWork.SaveCount);
        Assert.Equal([product.Image!.BlobName], _storage.Files.Keys);
        Assert.StartsWith($"products/{product.Id}/", product.Image.BlobName, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Create_with_a_staged_image_that_is_gone_saves_nothing()
    {
        var result = await CreateService().CreateAsync(new CreateProductRequest("Desk lamp", null, 10m, 1, _lamps.Id, Guid.NewGuid()));

        Assert.Equal(CatalogErrors.StagedImageNotFound, result.Error);
        Assert.Empty(_products.Items);
        Assert.Equal(0, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Create_with_invalid_data_writes_no_file_and_keeps_the_staged_one()
    {
        var staged = await StageAsync();

        var result = await CreateService(validate: false).CreateAsync(new CreateProductRequest("Desk lamp", null, 9.999m, 1, _lamps.Id, staged));

        Assert.Equal(DomainErrorCodes.PriceTooManyDecimals, result.Error.Code);
        Assert.Equal([ProductImageFiles.StagedName(staged)], _storage.Files.Keys);
    }

    [Fact]
    public async Task A_failed_save_deletes_the_new_file_and_keeps_the_staged_one_for_another_try()
    {
        var staged = await StageAsync();
        _unitOfWork.NextResult = Result.Failure(CommonErrors.InUse);

        var result = await CreateService().CreateAsync(new CreateProductRequest("Desk lamp", null, 10m, 1, _lamps.Id, staged));

        Assert.Equal(CommonErrors.InUse, result.Error);
        Assert.Equal([ProductImageFiles.StagedName(staged)], _storage.Files.Keys);
    }

    [Fact]
    public async Task A_staged_file_is_checked_again_on_save()
    {
        // Planted under a staged name without going through the checks.
        var planted = Guid.NewGuid();
        _storage.Files[ProductImageFiles.StagedName(planted)] = "<html>"u8.ToArray();

        var result = await CreateService().CreateAsync(new CreateProductRequest("Desk lamp", null, 10m, 1, _lamps.Id, planted));

        Assert.Equal(DomainErrorCodes.ProductImageFormatNotSupported, result.Error.Code);
        Assert.Empty(ProductFiles);
        Assert.Empty(_products.Items);
    }

    [Fact]
    public async Task Update_with_a_staged_image_replaces_the_old_file()
    {
        var product = AddProduct();
        var service = CreateService();
        await service.UpdateAsync(product.Id, Update(_lamps.Id) with { StagedImageId = await StageAsync() });
        var first = product.Image!.BlobName;

        var result = await service.UpdateAsync(product.Id, Update(_lamps.Id) with { StagedImageId = await StageAsync() });

        Assert.True(result.IsSuccess);
        Assert.NotEqual(first, product.Image!.BlobName);
        Assert.Equal([product.Image.BlobName], _storage.Files.Keys);
    }

    [Fact]
    public async Task Update_with_remove_image_clears_it_and_deletes_the_file()
    {
        var product = AddProduct();
        var service = CreateService();
        await service.UpdateAsync(product.Id, Update(_lamps.Id) with { StagedImageId = await StageAsync() });

        var result = await service.UpdateAsync(product.Id, Update(_lamps.Id) with { RemoveImage = true });

        Assert.True(result.IsSuccess);
        Assert.Null(product.Image);
        Assert.Empty(_storage.Files);
    }

    [Fact]
    public async Task Update_with_an_unreadable_token_writes_no_file()
    {
        var product = AddProduct();
        var staged = await StageAsync();

        var result = await CreateService().UpdateAsync(
            product.Id, Update(_lamps.Id, token: ConcurrencyTokens.Invalid) with { StagedImageId = staged });

        Assert.Equal(CommonErrors.ConcurrencyConflict, result.Error);
        Assert.Null(product.Image);
        Assert.Equal([ProductImageFiles.StagedName(staged)], _storage.Files.Keys);
    }

    [Fact]
    public async Task Set_active_on_a_missing_product_is_not_found()
    {
        var result = await CreateService().SetActiveAsync(Guid.NewGuid(), isActive: false);

        Assert.Equal(CatalogErrors.ProductNotFound, result.Error);
    }

    [Fact]
    public async Task Stats_count_all_and_active_products()
    {
        AddProduct();
        AddProduct().Deactivate();

        var stats = await CreateService().GetStatsAsync();

        Assert.Equal(1, stats.CategoryCount);
        Assert.Equal(2, stats.ProductCount);
        Assert.Equal(1, stats.ActiveProductCount);
        Assert.Equal(1, stats.HiddenProductCount);
    }
}
