using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Enums;
using eShopMonolith.Domain.Exceptions;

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
    public void A_fixed_amount_is_labelled_in_dollars()
    {
        Assert.Equal("-$5.00", ForProduct(DiscountType.FixedAmount, 5m).Label);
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
