using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Enums;
using eShopMonolith.Domain.Exceptions;
using eShopMonolith.Domain.Services;
using eShopMonolith.Domain.ValueObjects;

namespace eShopMonolith.Domain.Tests.Entities;

public sealed class OrderTests
{
    private static readonly Category Lamps = Category.Create("Lamps", null);
    private static readonly Customer Ana = Customer.Create("user-1", "Ana");

    private static DeliveryAddress Address() => DeliveryAddress.Create("Ana", "Main 1", "Skopje", "1000", "North Macedonia", "+389 70 000 000");

    private static Product NewProduct(decimal price = 10m, int stock = 5) => Product.Create("Lamp", null, price, stock, Lamps);

    // At the products' regular prices (no discounts); discounts: OrderWithDiscountTests.
    private static Order Place(params (Product Product, int Quantity)[] items) =>
        Order.Place("2026-001000", Ana, Address(), [.. items.Select(i => (i.Product, i.Quantity, PriceQuote.Regular(i.Product.Price.Value)))]);

    [Fact]
    public void A_line_without_a_product_is_a_domain_error_not_a_crash()
    {
        var exception = Assert.Throws<DomainException>(() =>
            Order.Place("2026-001000", Ana, Address(), [(null!, 1, PriceQuote.Regular(10m))]));

        Assert.Equal(DomainErrorCodes.OrderLineInvalid, exception.Code);
    }

    [Fact]
    public void The_subtotal_of_an_order_loaded_without_its_lines_is_an_error_not_zero()
    {
        // What EF Core builds for an order loaded without Include: its private constructor, no lines.
        var withoutLines = (Order)Activator.CreateInstance(typeof(Order), nonPublic: true)!;

        Assert.Throws<InvalidOperationException>(() => withoutLines.Subtotal);
        Assert.Throws<InvalidOperationException>(() => withoutLines.DiscountTotal);
    }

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
    public void Cancelling_without_the_products_loaded_changes_nothing()
    {
        // What EF Core builds when the lines are loaded without ThenInclude(l => l.Product): the second product is missing.
        var lamp = NewProduct(stock: 5);
        var order = Place((lamp, 2), (NewProduct(), 1));
        typeof(OrderLine).GetProperty(nameof(OrderLine.Product))!.SetValue(order.Lines[1], null);

        Assert.Throws<InvalidOperationException>(order.Cancel);

        // Checked before anything changed: still placed, and the first product got no stock back.
        Assert.Equal(OrderStatus.Placed, order.Status);
        Assert.Equal(3, lamp.Stock.Value);
    }

    [Fact]
    public void Cancelling_an_order_loaded_without_its_lines_is_an_error()
    {
        // Without its lines a cancel would give no stock back at all.
        var withoutLines = (Order)Activator.CreateInstance(typeof(Order), nonPublic: true)!;

        Assert.Throws<InvalidOperationException>(withoutLines.Cancel);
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
