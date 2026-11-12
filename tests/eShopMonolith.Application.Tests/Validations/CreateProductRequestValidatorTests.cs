using eShopMonolith.Application.Requests.Product;
using eShopMonolith.Application.Validations.Product;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.ValueObjects;
using FluentValidation.TestHelper;

namespace eShopMonolith.Application.Tests.Validations;

/// <summary>Also the full test of the shared product rules (<c>ProductRuleExtensions</c>).</summary>
public sealed class CreateProductRequestValidatorTests
{
    private static readonly CreateProductRequest Valid = new("Lamp", "A warm light.", 19.99m, 5, Guid.NewGuid());

    private readonly CreateProductRequestValidator _validator = new();

    [Fact]
    public void Valid_request_passes() =>
        _validator.TestValidate(Valid).ShouldNotHaveAnyValidationErrors();

    [Fact]
    public void Description_is_optional_and_stock_may_be_zero() =>
        _validator.TestValidate(Valid with { Description = null, Stock = 0 }).ShouldNotHaveAnyValidationErrors();

    [Fact]
    public void Name_is_required() =>
        _validator.TestValidate(Valid with { Name = "" })
            .ShouldHaveValidationErrorFor(x => x.Name).WithErrorMessage("Name is required.");

    [Fact]
    public void Name_may_be_as_long_as_the_limit_but_not_longer()
    {
        _validator.TestValidate(Valid with { Name = Text.OfLength(ProductName.MaxLength) }).ShouldNotHaveAnyValidationErrors();
        _validator.TestValidate(Valid with { Name = Text.OfLength(ProductName.MaxLength + 1) })
            .ShouldHaveValidationErrorFor(x => x.Name);
    }

    [Fact]
    public void Description_may_be_as_long_as_the_limit_but_not_longer()
    {
        _validator.TestValidate(Valid with { Description = Text.OfLength(Product.DescriptionMaxLength) })
            .ShouldNotHaveAnyValidationErrors();
        _validator.TestValidate(Valid with { Description = Text.OfLength(Product.DescriptionMaxLength + 1) })
            .ShouldHaveValidationErrorFor(x => x.Description);
    }

    [Theory]
    [InlineData(0.01)]
    [InlineData(1_000_000)]
    public void Price_inside_the_limits_passes(decimal price) =>
        _validator.TestValidate(Valid with { Price = price }).ShouldNotHaveAnyValidationErrors();

    [Fact]
    public void A_trailing_zero_is_not_a_third_decimal_place() =>
        // A decimal literal keeps its scale (1.500m has three decimals); [InlineData] would pass a double and lose it.
        _validator.TestValidate(Valid with { Price = 1.500m }).ShouldNotHaveAnyValidationErrors();

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Price_must_be_greater_than_zero(decimal price) =>
        _validator.TestValidate(Valid with { Price = price })
            .ShouldHaveValidationErrorFor(x => x.Price).WithErrorMessage("Price must be greater than zero.");

    [Fact]
    public void Price_cannot_be_greater_than_the_maximum() =>
        _validator.TestValidate(Valid with { Price = UnitPrice.MaxValue + 0.01m })
            .ShouldHaveValidationErrorFor(x => x.Price)
            // Formatted like the validator does it ({0:N0} in the current culture).
            .WithErrorMessage($"Price cannot be greater than {UnitPrice.MaxValue:N0}.");

    [Fact]
    public void Price_cannot_have_more_than_two_decimal_places() =>
        _validator.TestValidate(Valid with { Price = 9.999m })
            .ShouldHaveValidationErrorFor(x => x.Price)
            .WithErrorMessage($"Price cannot have more than {UnitPrice.DecimalPlaces} decimal places.");

    [Fact]
    public void Stock_cannot_be_negative() =>
        _validator.TestValidate(Valid with { Stock = -1 })
            .ShouldHaveValidationErrorFor(x => x.Stock).WithErrorMessage("Stock cannot be negative.");

    [Fact]
    public void Category_is_required() =>
        _validator.TestValidate(Valid with { CategoryId = Guid.Empty })
            .ShouldHaveValidationErrorFor(x => x.CategoryId).WithErrorMessage("Category is required.");
}
