using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Discount;
using eShopMonolith.Application.Services;
using eShopMonolith.Application.Tests.Fakes;
using eShopMonolith.Application.Validations.Discount;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Enums;

namespace eShopMonolith.Application.Tests.Services;

public sealed class ProductPricingTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task A_discount_counts_only_inside_its_window()
    {
        var category = Category.Create("Lamps", null);
        var lamp = Product.Create("Lamp", null, 100m, 1, category);
        var discounts = new FakeRepository<Discount>();
        discounts.Items.Add(Discount.Create("Week", DiscountType.Percentage, 10, null, category, Start.UtcDateTime, Start.UtcDateTime.AddDays(7)));
        var clock = new FakeTimeProvider(Start.AddDays(-1));
        var pricing = new ProductPricing(discounts, clock);
        ProductPriceInput[] input = [new(lamp.Id, category.Id, 100m)];

        var before = (await pricing.QuoteAsync(input))[lamp.Id];
        clock.Now = Start;
        var during = (await pricing.QuoteAsync(input))[lamp.Id];
        clock.Now = Start.AddDays(7);
        var after = (await pricing.QuoteAsync(input))[lamp.Id];

        Assert.Equal(100m, before.FinalPrice);
        Assert.Equal(90m, during.FinalPrice);
        Assert.Equal(100m, after.FinalPrice);
    }

    [Fact]
    public async Task No_products_need_no_query()
    {
        var pricing = new ProductPricing(new FakeRepository<Discount>(), TimeProvider.System);

        Assert.Empty(await pricing.QuoteAsync([]));
    }
}

public sealed class DiscountValidatorTests
{
    private static readonly DateTime Start = new(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(DiscountType.Percentage, 95)]
    [InlineData(DiscountType.Percentage, 2.5)]
    [InlineData(DiscountType.FixedAmount, 0)]
    public void Values_out_of_range_are_invalid(DiscountType type, decimal value)
    {
        var request = new CreateDiscountRequest("Sale", type, value, DiscountScope.Product, Guid.NewGuid(), Start, null);

        Assert.Contains(new CreateDiscountRequestValidator().Validate(request).Errors, e => e.PropertyName == nameof(request.Value));
    }

    [Fact]
    public void A_target_and_an_end_after_the_start_are_required()
    {
        var request = new CreateDiscountRequest("Sale", DiscountType.Percentage, 10, DiscountScope.Category, Guid.Empty, Start, Start);

        var errors = new CreateDiscountRequestValidator().Validate(request).Errors;

        Assert.Contains(errors, e => e.ErrorMessage == "Category is required.");
        Assert.Contains(errors, e => e.ErrorMessage == "The end must be after the start.");
    }
}
