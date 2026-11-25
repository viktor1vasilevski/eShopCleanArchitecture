using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Services;
using eShopMonolith.Application.Tests.Fakes;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Enums;
using eShopMonolith.Domain.Exceptions;

namespace eShopMonolith.Application.Tests.Services;

public sealed class BasketServiceTests
{
    private const string UserId = "user-ana";

    private readonly FakeBasketRepository _baskets = new();
    private readonly FakeRepository<Product> _products = new();
    private readonly FakeRepository<Customer> _customers = new();
    private readonly FakeRepository<Discount> _discounts = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly Customer _ana = Customer.Create(UserId, "Ana");
    private readonly Product _lamp = Product.Create("Lamp", null, 10m, 5, Category.Create("Lamps", null));

    public BasketServiceTests()
    {
        _customers.Items.Add(_ana);
        _products.Items.Add(_lamp);
    }

    private BasketService CreateService() =>
        new(_baskets, _products, _customers, new ProductPricing(_discounts, TimeProvider.System), _unitOfWork);

    private Basket BasketWith(Product product, int quantity)
    {
        var basket = Basket.Create(_ana);
        basket.AddItem(product, quantity);
        _baskets.Items.Add(basket);
        return basket;
    }

    [Fact]
    public async Task The_first_product_creates_the_customers_basket()
    {
        var result = await CreateService().AddAsync(UserId, _lamp.Id, 2);

        Assert.True(result.IsSuccess);
        var item = Assert.Single(Assert.Single(_baskets.Items).Items);
        Assert.Equal(_lamp.Id, item.ProductId);
        Assert.Equal(2, item.Quantity.Value);
        Assert.Equal(1, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Adding_a_product_that_is_already_in_the_basket_adds_units_to_its_line()
    {
        var basket = BasketWith(_lamp, 1);

        var result = await CreateService().AddAsync(UserId, _lamp.Id, 2);

        Assert.True(result.IsSuccess);
        Assert.Single(_baskets.Items);
        Assert.Equal(3, Assert.Single(basket.Items).Quantity.Value);
    }

    [Fact]
    public async Task An_unknown_product_is_not_available()
    {
        var result = await CreateService().AddAsync(UserId, Guid.NewGuid(), 1);

        Assert.Equal(OrderErrors.ProductNotAvailable, result.Error);
        Assert.Empty(_baskets.Items);
        Assert.Equal(0, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task A_hidden_product_cannot_be_added()
    {
        _lamp.Deactivate();

        var result = await CreateService().AddAsync(UserId, _lamp.Id, 1);

        Assert.Equal(DomainErrorCodes.BasketProductNotAvailable, result.Error.Code);
        Assert.Equal(0, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task A_user_who_is_not_a_customer_gets_no_basket()
    {
        var result = await CreateService().AddAsync("user-admin", _lamp.Id, 1);

        Assert.Equal(AccountErrors.NotACustomer, result.Error);
        Assert.Empty(_baskets.Items);
        Assert.Equal(0, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task More_units_than_in_stock_are_refused_and_not_saved()
    {
        BasketWith(_lamp, 4);

        var result = await CreateService().AddAsync(UserId, _lamp.Id, 2);

        Assert.Equal(OrderErrors.NotEnoughStock("Lamp", 5), result.Error);
        Assert.Equal(0, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task The_quantity_of_a_line_can_be_changed()
    {
        var basket = BasketWith(_lamp, 1);

        var result = await CreateService().ChangeQuantityAsync(UserId, _lamp.Id, 4);

        Assert.True(result.IsSuccess);
        Assert.Equal(4, Assert.Single(basket.Items).Quantity.Value);
        Assert.Equal(1, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Changing_a_quantity_without_a_basket_means_the_basket_is_empty()
    {
        var result = await CreateService().ChangeQuantityAsync(UserId, _lamp.Id, 2);

        Assert.Equal(OrderErrors.BasketEmpty, result.Error);
    }

    [Fact]
    public async Task Changing_a_product_that_is_not_in_the_basket_fails()
    {
        BasketWith(_lamp, 1);

        var result = await CreateService().ChangeQuantityAsync(UserId, Guid.NewGuid(), 2);

        Assert.Equal(DomainErrorCodes.BasketItemNotFound, result.Error.Code);
        Assert.Equal(0, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task A_quantity_above_the_stock_is_refused_and_not_saved()
    {
        BasketWith(_lamp, 1);

        var result = await CreateService().ChangeQuantityAsync(UserId, _lamp.Id, 6);

        Assert.Equal(OrderErrors.NotEnoughStock("Lamp", 5), result.Error);
        Assert.Equal(0, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task The_quantity_of_a_hidden_product_is_not_checked_against_the_stock()
    {
        // The line cannot be ordered anyway; the customer can still lower it or remove it.
        BasketWith(_lamp, 1);
        _lamp.Deactivate();

        var result = await CreateService().ChangeQuantityAsync(UserId, _lamp.Id, 6);

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task Removing_a_product_saves_the_basket_without_it()
    {
        var basket = BasketWith(_lamp, 1);

        var result = await CreateService().RemoveAsync(UserId, _lamp.Id);

        Assert.True(result.IsSuccess);
        Assert.True(basket.IsEmpty);
        Assert.Equal(1, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Removing_without_a_basket_succeeds_without_saving()
    {
        var result = await CreateService().RemoveAsync(UserId, _lamp.Id);

        Assert.True(result.IsSuccess);
        Assert.Equal(0, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task A_customer_without_a_basket_sees_an_empty_one()
    {
        var basket = await CreateService().GetAsync(UserId);

        Assert.True(basket.IsEmpty);
        Assert.Equal(0, await CreateService().GetItemCountAsync(UserId));
    }

    [Fact]
    public async Task The_basket_shows_the_current_discount_next_to_the_list_price()
    {
        BasketWith(_lamp, 2);
        _discounts.Items.Add(Discount.Create("Spring", DiscountType.Percentage, 20, _lamp, null, DateTime.UtcNow.AddDays(-1), null));

        var basket = await CreateService().GetAsync(UserId);

        var line = Assert.Single(basket.Lines);
        Assert.Equal(8m, line.UnitPrice);
        Assert.Equal(10m, line.ListUnitPrice);
        Assert.Equal("Spring", line.DiscountName);
        Assert.Equal(16m, basket.Total);
        Assert.Equal(4m, basket.Savings);
        Assert.True(basket.CanCheckout);
    }

    [Fact]
    public async Task A_hidden_product_stays_in_the_basket_as_a_problem_that_blocks_checkout()
    {
        BasketWith(_lamp, 1);
        _lamp.Deactivate();

        var basket = await CreateService().GetAsync(UserId);

        var line = Assert.Single(basket.Lines);
        Assert.False(line.IsAvailable);
        Assert.NotNull(line.Problem);
        Assert.False(basket.CanCheckout);
    }

    [Fact]
    public async Task The_item_count_is_the_number_of_units()
    {
        var basket = BasketWith(_lamp, 2);
        basket.AddItem(Product.Create("Soap", null, 3m, 10, Category.Create("Soaps", null)), 3);

        Assert.Equal(5, await CreateService().GetItemCountAsync(UserId));
    }
}
