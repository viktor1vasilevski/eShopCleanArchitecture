using eShopMonolith.Application.Requests.Product;
using eShopMonolith.Application.Validations.Product;
using FluentValidation.TestHelper;

namespace eShopMonolith.Application.Tests.Validations;

/// <summary>The shared product rules are tested in full in <see cref="CreateProductRequestValidatorTests"/>.</summary>
public sealed class UpdateProductRequestValidatorTests
{
    private static readonly UpdateProductRequest Valid = new("Lamp", "A warm light.", 19.99m, 5, Guid.NewGuid(), "AAAAAAAAB9E=");

    private readonly UpdateProductRequestValidator _validator = new();

    [Fact]
    public void Valid_request_passes() =>
        _validator.TestValidate(Valid).ShouldNotHaveAnyValidationErrors();

    [Fact]
    public void Concurrency_token_is_required() =>
        _validator.TestValidate(Valid with { ConcurrencyToken = "" }).ShouldHaveValidationErrorFor(x => x.ConcurrencyToken);

    [Fact]
    public void The_shared_product_rules_apply()
    {
        var result = _validator.TestValidate(Valid with { Name = "", Price = 0, Stock = -1, CategoryId = Guid.Empty });

        result.ShouldHaveValidationErrorFor(x => x.Name);
        result.ShouldHaveValidationErrorFor(x => x.Price);
        result.ShouldHaveValidationErrorFor(x => x.Stock);
        result.ShouldHaveValidationErrorFor(x => x.CategoryId);
    }
}
