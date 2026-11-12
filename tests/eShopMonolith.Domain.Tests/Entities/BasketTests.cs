using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Exceptions;

namespace eShopMonolith.Domain.Tests.Entities;

public sealed class BasketTests
{
    private static readonly Category Lamps = Category.Create("Lamps", null);
    private static readonly Customer Ana = Customer.Create("user-1", "Ana");

    private static Product NewProduct(string name = "Lamp") => Product.Create(name, null, 10m, 5, Lamps);

    [Fact]
    public void Adding_the_same_product_twice_adds_units_to_one_line()
    {
        var basket = Basket.Create(Ana);
        var lamp = NewProduct();

        basket.AddItem(lamp, 2);
        basket.AddItem(lamp, 3);

        var item = Assert.Single(basket.Items);
        Assert.Equal(5, item.Quantity.Value);
        Assert.Same(lamp, item.Product);
    }

    [Fact]
    public void A_hidden_product_cannot_be_added()
    {
        var lamp = NewProduct();
        lamp.Deactivate();

        var exception = Assert.Throws<DomainException>(() => Basket.Create(Ana).AddItem(lamp, 1));

        Assert.Equal(DomainErrorCodes.BasketProductNotAvailable, exception.Code);
    }

    [Theory]
    [InlineData(0, DomainErrorCodes.QuantityNotPositive)]
    [InlineData(100, DomainErrorCodes.QuantityTooLarge)]
    public void Quantity_must_be_one_to_ninety_nine(int quantity, string expectedCode)
    {
        var exception = Assert.Throws<DomainException>(() => Basket.Create(Ana).AddItem(NewProduct(), quantity));

        Assert.Equal(expectedCode, exception.Code);
    }

    [Fact]
    public void A_basket_holds_at_most_twenty_different_products()
    {
        var basket = Basket.Create(Ana);
        for (var i = 0; i < Basket.MaxLines; i++)
            basket.AddItem(NewProduct($"Lamp {i}"), 1);

        var exception = Assert.Throws<DomainException>(() => basket.AddItem(NewProduct("One too many"), 1));

        Assert.Equal(DomainErrorCodes.BasketTooManyLines, exception.Code);
    }

    [Fact]
    public void Change_remove_and_clear()
    {
        var basket = Basket.Create(Ana);
        var lamp = NewProduct();
        var desk = NewProduct("Desk");
        basket.AddItem(lamp, 1);
        basket.AddItem(desk, 1);

        basket.ChangeQuantity(lamp.Id, 4);
        basket.RemoveItem(desk.Id);
        basket.RemoveItem(desk.Id); // a double click is fine

        Assert.Equal(4, Assert.Single(basket.Items).Quantity.Value);
        Assert.Equal(DomainErrorCodes.BasketItemNotFound,
            Assert.Throws<DomainException>(() => basket.ChangeQuantity(desk.Id, 1)).Code);

        basket.Clear();
        Assert.True(basket.IsEmpty);
    }
}
