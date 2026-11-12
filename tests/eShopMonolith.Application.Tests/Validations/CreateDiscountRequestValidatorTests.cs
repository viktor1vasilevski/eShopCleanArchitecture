using eShopMonolith.Application.Requests.Discount;
using eShopMonolith.Application.Validations.Discount;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Enums;
using eShopMonolith.Domain.ValueObjects;
using FluentValidation.TestHelper;

namespace eShopMonolith.Application.Tests.Validations;

/// <summary>Also the full test of the shared discount rules (<c>DiscountRuleExtensions</c>).</summary>
public sealed class CreateDiscountRequestValidatorTests
{
    private static readonly DateTime Start = new(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);

    private static readonly CreateDiscountRequest Valid =
        new("Winter sale", DiscountType.Percentage, 20, DiscountScope.Product, Guid.NewGuid(), Start, Start.AddDays(7));

    private readonly CreateDiscountRequestValidator _validator = new();

    [Fact]
    public void Valid_request_passes() =>
        _validator.TestValidate(Valid).ShouldNotHaveAnyValidationErrors();

    [Fact]
    public void Name_is_required() =>
        _validator.TestValidate(Valid with { Name = "" })
            .ShouldHaveValidationErrorFor(x => x.Name).WithErrorMessage("Name is required.");

    [Fact]
    public void Name_may_be_as_long_as_the_limit_but_not_longer()
    {
        _validator.TestValidate(Valid with { Name = Text.OfLength(DiscountName.MaxLength) }).ShouldNotHaveAnyValidationErrors();
        _validator.TestValidate(Valid with { Name = Text.OfLength(DiscountName.MaxLength + 1) })
            .ShouldHaveValidationErrorFor(x => x.Name);
    }

    [Fact]
    public void Type_must_be_a_known_one() =>
        _validator.TestValidate(Valid with { Type = (DiscountType)0 })
            .ShouldHaveValidationErrorFor(x => x.Type).WithErrorMessage("Choose a percentage or a fixed amount.");

    [Theory]
    [InlineData(1)]
    [InlineData(Discount.MaxPercentage)]
    public void Percentage_from_1_to_the_maximum_passes(int value) =>
        _validator.TestValidate(Valid with { Value = value }).ShouldNotHaveAnyValidationErrors();

    [Theory]
    [InlineData(0)]
    [InlineData(Discount.MaxPercentage + 1)]
    [InlineData(2.5)]
    public void Percentage_outside_the_range_or_not_whole_fails(decimal value) =>
        _validator.TestValidate(Valid with { Value = value })
            .ShouldHaveValidationErrorFor(x => x.Value)
            .WithErrorMessage($"The percentage must be a whole number from 1 to {Discount.MaxPercentage}.");

    [Theory]
    [InlineData(0.01)]
    [InlineData(95)] // above the percentage maximum, but a fixed amount has its own limits
    [InlineData(1_000_000)]
    public void Fixed_amount_inside_the_limits_passes(decimal value) =>
        _validator.TestValidate(Valid with { Type = DiscountType.FixedAmount, Value = value }).ShouldNotHaveAnyValidationErrors();

    [Fact]
    public void Fixed_amount_must_be_greater_than_zero() =>
        _validator.TestValidate(Valid with { Type = DiscountType.FixedAmount, Value = 0 })
            .ShouldHaveValidationErrorFor(x => x.Value).WithErrorMessage("The amount must be greater than zero.");

    [Fact]
    public void Fixed_amount_cannot_be_greater_than_the_maximum_price() =>
        _validator.TestValidate(Valid with { Type = DiscountType.FixedAmount, Value = UnitPrice.MaxValue + 0.01m })
            .ShouldHaveValidationErrorFor(x => x.Value)
            // Formatted like the validator does it ({0:N0} in the current culture).
            .WithErrorMessage($"The amount cannot be greater than {UnitPrice.MaxValue:N0}.");

    [Fact]
    public void Fixed_amount_cannot_have_more_than_two_decimal_places() =>
        _validator.TestValidate(Valid with { Type = DiscountType.FixedAmount, Value = 1.234m })
            .ShouldHaveValidationErrorFor(x => x.Value)
            .WithErrorMessage($"The amount cannot have more than {UnitPrice.DecimalPlaces} decimal places.");

    [Fact]
    public void Scope_must_be_a_known_one() =>
        _validator.TestValidate(Valid with { Scope = (DiscountScope)0 })
            .ShouldHaveValidationErrorFor(x => x.Scope)
            .WithErrorMessage("Choose whether the discount is for a product or a category.");

    [Theory]
    [InlineData(DiscountScope.Product, "Product is required.")]
    [InlineData(DiscountScope.Category, "Category is required.")]
    public void Target_is_required_and_the_message_names_it(DiscountScope scope, string message) =>
        _validator.TestValidate(Valid with { Scope = scope, TargetId = Guid.Empty })
            .ShouldHaveValidationErrorFor(x => x.TargetId).WithErrorMessage(message);

    [Fact]
    public void End_is_optional() =>
        _validator.TestValidate(Valid with { EndsAtUtc = null }).ShouldNotHaveAnyValidationErrors();

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void End_must_be_after_the_start(int daysAfterStart) =>
        _validator.TestValidate(Valid with { EndsAtUtc = Start.AddDays(daysAfterStart) })
            .ShouldHaveValidationErrorFor(x => x.EndsAtUtc).WithErrorMessage("The end must be after the start.");
}
