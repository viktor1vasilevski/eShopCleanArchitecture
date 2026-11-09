using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Requests.Product;
using eShopMonolith.Application.Services;
using eShopMonolith.Application.Tests.Fakes;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Exceptions;

namespace eShopMonolith.Application.Tests.Services;

public sealed class ProductServiceTests
{
    private readonly FakeProductRepository _products = new();
    private readonly FakeRepository<Category> _categories = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly Category _lamps = Category.Create("Lamps", null);

    public ProductServiceTests() => _categories.Items.Add(_lamps);

    private ProductService CreateService() => new(_products, _categories, _unitOfWork);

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
        var result = await CreateService().CreateAsync(new CreateProductRequest("Desk lamp", null, 9.999m, 1, _lamps.Id));

        Assert.Equal(DomainErrorCodes.PriceTooManyDecimals, result.Error.Code);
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
