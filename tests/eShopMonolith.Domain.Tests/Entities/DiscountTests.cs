using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Enums;
using eShopMonolith.Domain.Exceptions;
using eShopMonolith.Domain.Services;
using eShopMonolith.Domain.ValueObjects;

namespace eShopMonolith.Domain.Tests.Entities;

public sealed class DiscountTests
{
    private static readonly DateTime Start = new(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly Category Clothes = Category.Create("Clothes", null);
    private static readonly Product Jacket = Product.Create("Jacket", null, 2000m, 5, Clothes);

    private static Discount ForProduct(DiscountType type, decimal value, DateTime? end = null) =>
        Discount.Create("Sale", type, value, Jacket, null, Start, end);

    private static Discount ForCategory(DiscountType type, decimal value) =>
        Discount.Create("Category sale", type, value, null, Clothes, Start, null);

    [Fact]
    public void Percentage_is_rounded_to_cents()
    {
        var discount = ForProduct(DiscountType.Percentage, 15);

        Assert.Equal(1.50m, discount.AmountOff(9.99m)); // 1.4985 -> 1.50
        Assert.Equal("-15%", discount.Label);
    }

    [Fact]
    public void A_fixed_amount_at_or_above_the_price_is_not_applied()
    {
        var discount = ForProduct(DiscountType.FixedAmount, 300m);

        Assert.Equal(300m, discount.AmountOff(2000m));
        Assert.Null(discount.AmountOff(300m));
        Assert.Null(discount.AmountOff(250m));
    }

    [Theory]
    [InlineData(DiscountType.Percentage, 0)]
    [InlineData(DiscountType.Percentage, 91)]
    [InlineData(DiscountType.Percentage, 10.5)]
    [InlineData(DiscountType.FixedAmount, 0)]
    [InlineData(DiscountType.FixedAmount, 1.005)]
    public void Invalid_values_are_rejected(DiscountType type, decimal value)
    {
        Assert.Equal(DomainErrorCodes.DiscountValueInvalid, Assert.Throws<DomainException>(() => ForProduct(type, value)).Code);
    }

    [Fact]
    public void Exactly_one_target_is_required()
    {
        Assert.Equal(DomainErrorCodes.DiscountTargetRequired,
            Assert.Throws<DomainException>(() => Discount.Create("Sale", DiscountType.Percentage, 10, null, null, Start, null)).Code);
        Assert.Equal(DomainErrorCodes.DiscountTargetRequired,
            Assert.Throws<DomainException>(() => Discount.Create("Sale", DiscountType.Percentage, 10, Jacket, Clothes, Start, null)).Code);
    }

    [Fact]
    public void The_end_must_be_after_the_start()
    {
        var exception = Assert.Throws<DomainException>(() => ForProduct(DiscountType.Percentage, 10, end: Start));

        Assert.Equal(DomainErrorCodes.DiscountDatesInvalid, exception.Code);
    }

    [Fact]
    public void Status_follows_the_dates_start_inclusive_end_exclusive()
    {
        var end = Start.AddDays(10);
        var discount = ForProduct(DiscountType.Percentage, 10, end);

        Assert.Equal(DiscountStatus.Scheduled, discount.GetStatus(Start.AddTicks(-1)));
        Assert.Equal(DiscountStatus.Active, discount.GetStatus(Start));
        Assert.Equal(DiscountStatus.Active, discount.GetStatus(end.AddTicks(-1)));
        Assert.Equal(DiscountStatus.Expired, discount.GetStatus(end));

        discount.Disable();
        Assert.Equal(DiscountStatus.Disabled, discount.GetStatus(Start.AddDays(1)));
    }

    [Fact]
    public void Scope_and_target_follow_the_entity_given()
    {
        var discount = ForCategory(DiscountType.Percentage, 10);

        Assert.Equal(DiscountScope.Category, discount.Scope);
        Assert.Equal(Clothes.Id, discount.CategoryId);
        Assert.Null(discount.ProductId);
        Assert.True(discount.AppliesTo(Jacket.Id, Clothes.Id));
    }
}

public sealed class PriceCalculatorTests
{
    private static readonly DateTime Now = new(2026, 12, 5, 12, 0, 0, DateTimeKind.Utc);
    private static readonly Category Clothes = Category.Create("Clothes", null);
    private static readonly Product Jacket = Product.Create("Jacket", null, 2000m, 5, Clothes);

    private static PriceQuote Quote(params Discount[] discounts) =>
        PriceCalculator.Quote(2000m, Jacket.Id, Clothes.Id, discounts, Now);

    [Fact]
    public void The_best_discount_wins_and_they_do_not_stack()
    {
        var category = Discount.Create("Clothes -10%", DiscountType.Percentage, 10, null, Clothes, Now.AddDays(-1), null); // -200
        var product = Discount.Create("Jacket -300", DiscountType.FixedAmount, 300m, Jacket, null, Now.AddDays(-1), null);  // -300

        var quote = Quote(category, product);

        Assert.Equal(1700m, quote.FinalPrice);
        Assert.Equal("Jacket -300", quote.DiscountName);
        Assert.Equal(300m, quote.Savings);
    }

    [Fact]
    public void On_a_tie_the_product_discount_wins()
    {
        var category = Discount.Create("Category", DiscountType.FixedAmount, 200m, null, Clothes, Now.AddDays(-1), null);
        var product = Discount.Create("Product", DiscountType.Percentage, 10, Jacket, null, Now.AddDays(-1), null);

        Assert.Equal("Product", Quote(category, product).DiscountName);
    }

    [Fact]
    public void Inactive_discounts_are_ignored()
    {
        var scheduled = Discount.Create("Later", DiscountType.Percentage, 50, Jacket, null, Now.AddDays(1), null);
        var disabled = Discount.Create("Off", DiscountType.Percentage, 50, Jacket, null, Now.AddDays(-1), null);
        disabled.Disable();

        var quote = Quote(scheduled, disabled);

        Assert.False(quote.HasDiscount);
        Assert.Equal(2000m, quote.FinalPrice);
    }

    [Fact]
    public void Other_products_and_categories_are_ignored()
    {
        var other = Product.Create("Shoes", null, 100m, 1, Category.Create("Shoes", null));
        var discount = Discount.Create("Shoes", DiscountType.Percentage, 50, other, null, Now.AddDays(-1), null);

        Assert.False(Quote(discount).HasDiscount);
    }
}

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
