using eShopMonolith.Application.Requests.Account;
using eShopMonolith.Application.Validations.Account;
using eShopMonolith.Domain.ValueObjects;
using FluentValidation.TestHelper;

namespace eShopMonolith.Application.Tests.Validations;

public sealed class RegisterRequestValidatorTests
{
    private static readonly RegisterRequest Valid = new("Ana", "ana@example.com", "Secret-1!", "Secret-1!");

    private readonly RegisterRequestValidator _validator = new();

    [Fact]
    public void Valid_request_passes() =>
        _validator.TestValidate(Valid).ShouldNotHaveAnyValidationErrors();

    [Fact]
    public void Empty_fields_are_required()
    {
        var result = _validator.TestValidate(Valid with { DisplayName = " ", Email = "", Password = "", ConfirmPassword = "" });

        result.ShouldHaveValidationErrorFor(x => x.DisplayName).WithErrorMessage("Display name is required.");
        result.ShouldHaveValidationErrorFor(x => x.Email).WithErrorMessage("Email is required.");
        result.ShouldHaveValidationErrorFor(x => x.Password).WithErrorMessage("Password is required.");
    }

    [Fact]
    public void Email_must_look_like_an_email() =>
        _validator.TestValidate(Valid with { Email = "ana.example.com" })
            .ShouldHaveValidationErrorFor(x => x.Email).WithErrorMessage("Enter a valid email address.");

    [Fact]
    public void Password_may_be_as_long_as_the_limit_but_not_longer()
    {
        var atLimit = Text.OfLength(LoginRequestValidator.MaxLength);
        var overLimit = Text.OfLength(LoginRequestValidator.MaxLength + 1);

        _validator.TestValidate(Valid with { Password = atLimit, ConfirmPassword = atLimit }).ShouldNotHaveAnyValidationErrors();
        _validator.TestValidate(Valid with { Password = overLimit, ConfirmPassword = overLimit })
            .ShouldHaveValidationErrorFor(x => x.Password);
    }

    [Fact]
    public void Passwords_must_match() =>
        _validator.TestValidate(Valid with { ConfirmPassword = "Secret-2!" })
            .ShouldHaveValidationErrorFor(x => x.ConfirmPassword).WithErrorMessage("The passwords do not match.");

    [Fact]
    public void Display_name_follows_the_domain_limits() =>
        // The display-name rule is shared with ChangeDisplayNameRequestValidator, which tests every limit.
        _validator.TestValidate(Valid with { DisplayName = Text.OfLength(DisplayName.MaxLength + 1) })
            .ShouldHaveValidationErrorFor(x => x.DisplayName);
}
