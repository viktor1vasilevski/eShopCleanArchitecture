using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Exceptions;

namespace eShopMonolith.Domain.Tests.Entities;

public sealed class CategoryTests
{
    [Fact]
    public void Create_sets_name_and_description()
    {
        var category = Category.Create(" Lamps ", " Lights for every room ");

        Assert.Equal("Lamps", category.Name.Value);
        Assert.Equal("Lights for every room", category.Description);
        Assert.Empty(category.Products);
    }

    [Fact]
    public void Blank_description_is_stored_as_null()
    {
        var category = Category.Create("Lamps", "   ");

        Assert.Null(category.Description);
    }

    [Fact]
    public void Too_long_description_is_rejected()
    {
        var exception = Assert.Throws<DomainException>(
            () => Category.Create("Lamps", new string('a', Category.DescriptionMaxLength + 1)));

        Assert.Equal(DomainErrorCodes.CategoryDescriptionTooLong, exception.Code);
    }

    [Fact]
    public void Rename_replaces_the_name()
    {
        var category = Category.Create("Lamps", null);

        category.Rename("Lighting");

        Assert.Equal("Lighting", category.Name.Value);
    }
}

public sealed class ProductTests
{
    private static readonly Category Lamps = Category.Create("Lamps", null);

    private static Product NewProduct(int stock = 5) =>
        Product.Create("Desk lamp", "Bright", 49.90m, stock, Lamps);

    [Fact]
    public void Create_makes_an_active_product_in_the_category()
    {
        var product = NewProduct();

        Assert.True(product.IsActive);
        Assert.Equal("Desk lamp", product.Name.Value);
        Assert.Equal(49.90m, product.Price.Value);
        Assert.Equal(5, product.Stock.Value);
        Assert.Same(Lamps, product.Category);
        Assert.Equal(Lamps.Id, product.CategoryId);
    }

    [Fact]
    public void A_category_is_required()
    {
        var exception = Assert.Throws<DomainException>(() => Product.Create("Desk lamp", null, 1m, 0, null!));

        Assert.Equal(DomainErrorCodes.ProductCategoryRequired, exception.Code);
    }

    [Fact]
    public void Stock_never_goes_below_zero()
    {
        var product = NewProduct(stock: 2);

        var exception = Assert.Throws<DomainException>(() => product.DecreaseStock(3));

        Assert.Equal(DomainErrorCodes.StockInsufficient, exception.Code);
        Assert.Equal(2, product.Stock.Value);
    }

    [Fact]
    public void Increase_and_decrease_stock()
    {
        var product = NewProduct(stock: 2);

        product.IncreaseStock(3);
        product.DecreaseStock(5);

        Assert.Equal(0, product.Stock.Value);
        Assert.False(product.IsInStock);
    }

    [Fact]
    public void Deactivate_and_activate()
    {
        var product = NewProduct();

        product.Deactivate();
        Assert.False(product.IsActive);

        product.Activate();
        Assert.True(product.IsActive);
    }

    [Fact]
    public void Move_to_another_category_updates_the_navigation_and_the_key()
    {
        var product = NewProduct();
        var desks = Category.Create("Desks", null);

        product.MoveToCategory(desks);

        Assert.Same(desks, product.Category);
        Assert.Equal(desks.Id, product.CategoryId);
    }

    [Fact]
    public void Invalid_price_change_keeps_the_old_price()
    {
        var product = NewProduct();

        Assert.Throws<DomainException>(() => product.ChangePrice(0));

        Assert.Equal(49.90m, product.Price.Value);
    }
}
