using eShopMonolith.Application.Requests.Product;
using eShopMonolith.Application.Validations.Product;
using FluentValidation.TestHelper;

namespace eShopMonolith.Application.Tests.Validations;

public sealed class AddStockRequestValidatorTests
{
    private readonly AddStockRequestValidator _validator = new();

    [Theory]
    [InlineData(1)]
    [InlineData(AddStockRequest.MaxQuantity)]
    public void The_limits_themselves_are_allowed(int quantity) =>
        _validator.TestValidate(new AddStockRequest(quantity)).ShouldNotHaveAnyValidationErrors();

    [Theory]
    [InlineData(0)]
    [InlineData(AddStockRequest.MaxQuantity + 1)]
    public void One_step_outside_the_limits_is_refused(int quantity) =>
        _validator.TestValidate(new AddStockRequest(quantity)).ShouldHaveValidationErrorFor(x => x.Quantity)
            .WithErrorMessage("Enter a number between 1 and 10,000.");
}
