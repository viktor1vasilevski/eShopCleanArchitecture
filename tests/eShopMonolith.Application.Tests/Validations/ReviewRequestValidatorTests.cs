using eShopMonolith.Application.Requests.Review;
using eShopMonolith.Application.Validations.Review;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.ValueObjects;
using FluentValidation.TestHelper;

namespace eShopMonolith.Application.Tests.Validations;

public sealed class ReviewRequestValidatorTests
{
    private static readonly ReviewRequest Valid = new(4, "Smells great", "Soft beard after one week.");

    private readonly ReviewRequestValidator _validator = new();

    [Fact]
    public void Valid_request_passes() =>
        _validator.TestValidate(Valid).ShouldNotHaveAnyValidationErrors();

    [Fact]
    public void Title_is_optional() =>
        _validator.TestValidate(Valid with { Title = null }).ShouldNotHaveAnyValidationErrors();

    [Theory]
    [InlineData(Rating.Min)]
    [InlineData(Rating.Max)]
    public void Rating_inside_the_range_passes(int rating) =>
        _validator.TestValidate(Valid with { Rating = rating }).ShouldNotHaveAnyValidationErrors();

    [Theory]
    [InlineData(Rating.Min - 1)]
    [InlineData(Rating.Max + 1)]
    public void Rating_outside_the_range_fails(int rating) =>
        _validator.TestValidate(Valid with { Rating = rating })
            .ShouldHaveValidationErrorFor(x => x.Rating)
            .WithErrorMessage($"Choose a rating from {Rating.Min} to {Rating.Max} stars.");

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Text_is_required(string text) =>
        _validator.TestValidate(Valid with { Text = text })
            .ShouldHaveValidationErrorFor(x => x.Text).WithErrorMessage("Review text is required.");

    [Fact]
    public void Title_may_be_as_long_as_the_limit_but_not_longer()
    {
        _validator.TestValidate(Valid with { Title = Text.OfLength(Review.TitleMaxLength) })
            .ShouldNotHaveAnyValidationErrors();
        _validator.TestValidate(Valid with { Title = Text.OfLength(Review.TitleMaxLength + 1) })
            .ShouldHaveValidationErrorFor(x => x.Title);
    }

    [Fact]
    public void Text_may_be_as_long_as_the_limit_but_not_longer()
    {
        _validator.TestValidate(Valid with { Text = Text.OfLength(Review.TextMaxLength) })
            .ShouldNotHaveAnyValidationErrors();
        _validator.TestValidate(Valid with { Text = Text.OfLength(Review.TextMaxLength + 1) })
            .ShouldHaveValidationErrorFor(x => x.Text);
    }
}
