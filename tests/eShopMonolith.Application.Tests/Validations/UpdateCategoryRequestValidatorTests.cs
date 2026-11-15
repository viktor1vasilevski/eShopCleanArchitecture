using eShopMonolith.Application.Requests.Category;
using eShopMonolith.Application.Validations.Category;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.ValueObjects;
using FluentValidation.TestHelper;

namespace eShopMonolith.Application.Tests.Validations;

public sealed class UpdateCategoryRequestValidatorTests
{
    private static readonly UpdateCategoryRequest Valid = new("Beard Oils", "Nourishing oils.", "AAAAAAAAB9E=");

    private readonly UpdateCategoryRequestValidator _validator = new();

    [Fact]
    public void Valid_request_passes() =>
        _validator.TestValidate(Valid).ShouldNotHaveAnyValidationErrors();

    [Fact]
    public void The_concurrency_token_is_required() =>
        _validator.TestValidate(Valid with { ConcurrencyToken = "" }).ShouldHaveValidationErrorFor(x => x.ConcurrencyToken);

    [Fact]
    public void Description_is_optional() =>
        _validator.TestValidate(Valid with { Description = null }).ShouldNotHaveAnyValidationErrors();

    [Fact]
    public void Name_is_required() =>
        _validator.TestValidate(Valid with { Name = "" })
            .ShouldHaveValidationErrorFor(x => x.Name).WithErrorMessage("Name is required.");

    [Fact]
    public void Name_may_be_as_long_as_the_limit_but_not_longer()
    {
        _validator.TestValidate(Valid with { Name = Text.OfLength(CategoryName.MaxLength) }).ShouldNotHaveAnyValidationErrors();
        _validator.TestValidate(Valid with { Name = Text.OfLength(CategoryName.MaxLength + 1) })
            .ShouldHaveValidationErrorFor(x => x.Name);
    }

    [Fact]
    public void Description_may_be_as_long_as_the_limit_but_not_longer()
    {
        _validator.TestValidate(Valid with { Description = Text.OfLength(Category.DescriptionMaxLength) })
            .ShouldNotHaveAnyValidationErrors();
        _validator.TestValidate(Valid with { Description = Text.OfLength(Category.DescriptionMaxLength + 1) })
            .ShouldHaveValidationErrorFor(x => x.Description);
    }
}
