using eShopMonolith.Application.Requests.Account;
using eShopMonolith.Application.Requests.Product;
using eShopMonolith.Application.Validations.Account;
using eShopMonolith.Application.Validations.Product;

namespace eShopMonolith.Application.Tests.Validations;

public sealed class CatalogValidatorTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(9.999)]
    [InlineData(1_000_001)]
    public void Product_price_out_of_range_or_with_too_many_decimals_is_invalid(decimal price)
    {
        var result = new CreateProductRequestValidator().Validate(new CreateProductRequest("Lamp", null, price, 1, Guid.NewGuid()));

        Assert.Contains(result.Errors, e => e.PropertyName == nameof(CreateProductRequest.Price));
    }

    [Fact]
    public void Product_needs_a_category_and_non_negative_stock()
    {
        var result = new CreateProductRequestValidator().Validate(new CreateProductRequest("Lamp", null, 1m, -1, Guid.Empty));

        Assert.Contains(result.Errors, e => e.PropertyName == nameof(CreateProductRequest.CategoryId));
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(CreateProductRequest.Stock));
    }

    [Fact]
    public void Product_update_needs_a_concurrency_token()
    {
        var result = new UpdateProductRequestValidator().Validate(new UpdateProductRequest("Lamp", null, 1m, 1, Guid.NewGuid(), ""));

        Assert.Contains(result.Errors, e => e.PropertyName == nameof(UpdateProductRequest.ConcurrencyToken));
    }

    [Fact]
    public void New_password_must_differ_and_be_confirmed()
    {
        var result = new ChangePasswordRequestValidator().Validate(new ChangePasswordRequest("Same-1!aa", "Same-1!aa", "Other"));

        Assert.Contains(result.Errors, e => e.ErrorMessage == "The new password must be different from the current one.");
        Assert.Contains(result.Errors, e => e.ErrorMessage == "The new passwords do not match.");
    }
}
