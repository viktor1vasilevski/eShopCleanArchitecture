using eShopMonolith.Application.Requests.Account;
using eShopMonolith.Application.Validations.Account;
using FluentValidation.TestHelper;

namespace eShopMonolith.Application.Tests.Validations;

public sealed class DeleteAccountRequestValidatorTests
{
    private readonly DeleteAccountRequestValidator _validator = new();

    [Fact]
    public void Valid_request_passes() =>
        _validator.TestValidate(new DeleteAccountRequest("any-password")).ShouldNotHaveAnyValidationErrors();

    [Fact]
    public void Password_is_required_to_confirm() =>
        _validator.TestValidate(new DeleteAccountRequest(""))
            .ShouldHaveValidationErrorFor(x => x.Password).WithErrorMessage("Enter your password to confirm.");

    [Fact]
    public void Password_may_be_as_long_as_the_limit_but_not_longer()
    {
        _validator.TestValidate(new DeleteAccountRequest(Text.OfLength(LoginRequestValidator.MaxLength)))
            .ShouldNotHaveAnyValidationErrors();
        _validator.TestValidate(new DeleteAccountRequest(Text.OfLength(LoginRequestValidator.MaxLength + 1)))
            .ShouldHaveValidationErrorFor(x => x.Password);
    }
}
