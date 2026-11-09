using eShopMonolith.Application.Requests.Account;
using eShopMonolith.Application.Validations.Account;

namespace eShopMonolith.Application.Tests.Validations;

public sealed class LoginRequestValidatorTests
{
    private readonly LoginRequestValidator _validator = new();

    [Fact]
    public void Valid_request_passes()
    {
        var result = _validator.Validate(new LoginRequest("admin@example.com", "any-password", RememberMe: false));

        Assert.True(result.IsValid);
    }

    [Fact]
    public void Empty_fields_are_required()
    {
        var result = _validator.Validate(new LoginRequest("", "", RememberMe: false));

        Assert.Contains(result.Errors, e => e.PropertyName == nameof(LoginRequest.Email) && e.ErrorMessage == "Email is required.");
        Assert.Contains(result.Errors, e => e.PropertyName == nameof(LoginRequest.Password) && e.ErrorMessage == "Password is required.");
    }

    [Fact]
    public void Email_must_look_like_an_email()
    {
        var result = _validator.Validate(new LoginRequest("not-an-email", "any-password", RememberMe: false));

        Assert.Contains(result.Errors, e => e.ErrorMessage == "Enter a valid email address.");
    }

    [Fact]
    public void Overlong_password_is_rejected()
    {
        var result = _validator.Validate(new LoginRequest("admin@example.com", new string('x', LoginRequestValidator.MaxLength + 1), RememberMe: false));

        Assert.Contains(result.Errors, e => e.PropertyName == nameof(LoginRequest.Password));
    }
}
