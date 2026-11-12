using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Enums;
using eShopMonolith.Domain.Services;

namespace eShopMonolith.Domain.Tests.Entities;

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
