using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Exceptions;
using eShopMonolith.Domain.Services;
using eShopMonolith.Domain.ValueObjects;

namespace eShopMonolith.Domain.Tests.Entities;

public sealed class OrderWithDiscountTests
{
    private static readonly Customer Ana = Customer.Create("user-1", "Ana");

    [Fact]
    public void A_line_keeps_list_price_discount_and_paid_price()
    {
        var lamp = Product.Create("Lamp", null, 10m, 5, Category.Create("Lamps", null));
        var quote = new PriceQuote(10m, 8m, "Spring", "-20%");

        var order = Order.Place("2026-001000", Ana, Address(), [(lamp, 2, quote)]);

        var line = Assert.Single(order.Lines);
        Assert.Equal(8m, line.UnitPrice.Value);
        Assert.Equal(10m, line.ListUnitPrice.Value);
        Assert.Equal("Spring", line.DiscountName);
        Assert.Equal(16m, order.Total);
        Assert.Equal(20m, order.Subtotal);
        Assert.Equal(4m, order.DiscountTotal);
    }

    [Fact]
    public void A_stale_price_is_rejected_and_nothing_changes()
    {
        var lamp = Product.Create("Lamp", null, 10m, 5, Category.Create("Lamps", null));
        var stale = PriceQuote.Regular(9m); // the admin changed the price in the meantime

        var exception = Assert.Throws<DomainException>(() => Order.Place("2026-001000", Ana, Address(), [(lamp, 1, stale)]));

        Assert.Equal(DomainErrorCodes.OrderLineInvalid, exception.Code);
        Assert.Equal(5, lamp.Stock.Value);
    }

    private static DeliveryAddress Address() => DeliveryAddress.Create("Ana", "Main 1", "Skopje", "1000", "MK", "+389 70 000 000");
}
