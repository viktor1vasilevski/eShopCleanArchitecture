using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Enums;
using eShopMonolith.Domain.Exceptions;
using eShopMonolith.Domain.ValueObjects;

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

public sealed class OrderTests
{
    private static readonly Category Lamps = Category.Create("Lamps", null);
    private static readonly Customer Ana = Customer.Create("user-1", "Ana");

    private static DeliveryAddress Address() => DeliveryAddress.Create("Ana", "Main 1", "Skopje", "1000", "North Macedonia", "+389 70 000 000");

    private static Product NewProduct(decimal price = 10m, int stock = 5) => Product.Create("Lamp", null, price, stock, Lamps);

    private static Order Place(params (Product Product, int Quantity)[] items) => Order.Place("2026-001000", Ana, Address(), items);

    [Fact]
    public void Placing_takes_the_stock_and_freezes_name_and_price()
    {
        var lamp = NewProduct(price: 12.50m, stock: 5);
        var desk = NewProduct(price: 100m, stock: 1);

        var order = Place((lamp, 2), (desk, 1));

        Assert.Equal(OrderStatus.Placed, order.Status);
        Assert.Equal(3, lamp.Stock.Value);
        Assert.Equal(0, desk.Stock.Value);
        Assert.Equal(125m, order.Total);
        Assert.Same(Ana, order.Customer);

        lamp.ChangePrice(99m);
        Assert.Equal(12.50m, order.Lines[0].UnitPrice.Value);
        Assert.Equal("Lamp", order.Lines[0].ProductName);
    }

    [Fact]
    public void Not_enough_stock_changes_no_product()
    {
        var lamp = NewProduct(stock: 5);
        var desk = NewProduct(stock: 1);

        var exception = Assert.Throws<DomainException>(() => Place((lamp, 2), (desk, 2)));

        Assert.Equal(DomainErrorCodes.StockInsufficient, exception.Code);
        Assert.Equal(5, lamp.Stock.Value); // the first line was not taken either
        Assert.Equal(1, desk.Stock.Value);
    }

    [Fact]
    public void A_hidden_product_cannot_be_ordered()
    {
        var lamp = NewProduct();
        lamp.Deactivate();

        Assert.Equal(DomainErrorCodes.OrderProductNotAvailable, Assert.Throws<DomainException>(() => Place((lamp, 1))).Code);
    }

    [Fact]
    public void An_order_needs_lines()
    {
        Assert.Equal(DomainErrorCodes.OrderEmpty, Assert.Throws<DomainException>(() => Place()).Code);
    }

    [Fact]
    public void Cancelling_gives_the_stock_back()
    {
        var lamp = NewProduct(stock: 5);
        var order = Place((lamp, 3));

        order.Cancel();

        Assert.Equal(OrderStatus.Cancelled, order.Status);
        Assert.Equal(5, lamp.Stock.Value);
    }

    [Fact]
    public void Ship_then_deliver_and_no_cancel_after_shipping()
    {
        var order = Place((NewProduct(), 1));

        order.Ship();
        Assert.Equal(DomainErrorCodes.OrderInvalidTransition, Assert.Throws<DomainException>(order.Cancel).Code);
        order.Deliver();

        Assert.Equal(OrderStatus.Delivered, order.Status);
        Assert.False(order.IsOpen);
    }

    [Fact]
    public void Delivering_a_placed_order_is_not_allowed()
    {
        var order = Place((NewProduct(), 1));

        Assert.Equal(DomainErrorCodes.OrderInvalidTransition, Assert.Throws<DomainException>(order.Deliver).Code);
    }

    [Fact]
    public void Only_finished_orders_can_be_anonymised()
    {
        var order = Place((NewProduct(), 1));
        Assert.Equal(DomainErrorCodes.OrderStillOpen, Assert.Throws<DomainException>(order.Anonymise).Code);

        order.Cancel();
        order.Anonymise();

        Assert.Null(order.CustomerId);
        Assert.Null(order.Customer);
        Assert.Equal("Deleted customer", order.DeliveryAddress.FullName);
    }

    [Fact]
    public void Address_fields_are_required()
    {
        var exception = Assert.Throws<DomainException>(() => DeliveryAddress.Create("Ana", " ", "Skopje", "1000", "MK", "070"));

        Assert.Equal(DomainErrorCodes.AddressFieldRequired, exception.Code);
    }
}
