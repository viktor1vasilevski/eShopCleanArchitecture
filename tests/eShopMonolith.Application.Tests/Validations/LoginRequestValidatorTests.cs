using eShopMonolith.Application.Requests.Account;
using eShopMonolith.Application.Validations.Account;
using FluentValidation.TestHelper;

namespace eShopMonolith.Application.Tests.Validations;

public sealed class LoginRequestValidatorTests
{
    private static readonly LoginRequest Valid = new("admin@example.com", "any-password", RememberMe: false);

    private readonly LoginRequestValidator _validator = new();

    [Fact]
    public void Valid_request_passes() =>
        _validator.TestValidate(Valid).ShouldNotHaveAnyValidationErrors();

    [Fact]
    public void Empty_fields_are_required()
    {
        var result = _validator.TestValidate(Valid with { Email = "", Password = "" });

        result.ShouldHaveValidationErrorFor(x => x.Email).WithErrorMessage("Email is required.");
        result.ShouldHaveValidationErrorFor(x => x.Password).WithErrorMessage("Password is required.");
    }

    [Fact]
    public void Email_must_look_like_an_email() =>
        _validator.TestValidate(Valid with { Email = "not-an-email" })
            .ShouldHaveValidationErrorFor(x => x.Email).WithErrorMessage("Enter a valid email address.");

    [Fact]
    public void Email_may_be_as_long_as_the_limit_but_not_longer()
    {
        const string domain = "@example.com";
        var atLimit = Text.OfLength(LoginRequestValidator.MaxLength - domain.Length) + domain;

        _validator.TestValidate(Valid with { Email = atLimit }).ShouldNotHaveValidationErrorFor(x => x.Email);
        _validator.TestValidate(Valid with { Email = "a" + atLimit }).ShouldHaveValidationErrorFor(x => x.Email);
    }

    [Fact]
    public void Password_may_be_as_long_as_the_limit_but_not_longer()
    {
        _validator.TestValidate(Valid with { Password = Text.OfLength(LoginRequestValidator.MaxLength) })
            .ShouldNotHaveValidationErrorFor(x => x.Password);
        _validator.TestValidate(Valid with { Password = Text.OfLength(LoginRequestValidator.MaxLength + 1) })
            .ShouldHaveValidationErrorFor(x => x.Password);
    }
}
