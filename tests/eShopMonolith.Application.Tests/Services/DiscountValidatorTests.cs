using eShopMonolith.Application.Requests.Discount;
using eShopMonolith.Application.Validations.Discount;
using eShopMonolith.Domain.Enums;

namespace eShopMonolith.Application.Tests.Services;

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
