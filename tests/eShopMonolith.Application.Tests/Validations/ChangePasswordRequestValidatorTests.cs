using eShopMonolith.Application.Requests.Account;
using eShopMonolith.Application.Validations.Account;
using FluentValidation.TestHelper;

namespace eShopMonolith.Application.Tests.Validations;

public sealed class ChangePasswordRequestValidatorTests
{
    private static readonly ChangePasswordRequest Valid = new("Old-1!aa", "New-1!aa", "New-1!aa");

    private readonly ChangePasswordRequestValidator _validator = new();

    [Fact]
    public void Valid_request_passes() =>
        _validator.TestValidate(Valid).ShouldNotHaveAnyValidationErrors();

    [Fact]
    public void Both_passwords_are_required()
    {
        var result = _validator.TestValidate(Valid with { CurrentPassword = "", NewPassword = "" });

        result.ShouldHaveValidationErrorFor(x => x.CurrentPassword).WithErrorMessage("Current password is required.");
        result.ShouldHaveValidationErrorFor(x => x.NewPassword).WithErrorMessage("New password is required.");
    }

    [Fact]
    public void New_password_must_differ_from_the_current_one() =>
        _validator.TestValidate(Valid with { NewPassword = Valid.CurrentPassword, ConfirmNewPassword = Valid.CurrentPassword })
            .ShouldHaveValidationErrorFor(x => x.NewPassword)
            .WithErrorMessage("The new password must be different from the current one.");

    [Fact]
    public void New_password_must_be_confirmed() =>
        _validator.TestValidate(Valid with { ConfirmNewPassword = "Other-1!aa" })
            .ShouldHaveValidationErrorFor(x => x.ConfirmNewPassword).WithErrorMessage("The new passwords do not match.");

    [Fact]
    public void Passwords_may_be_as_long_as_the_limit_but_not_longer()
    {
        var atLimit = Text.OfLength(LoginRequestValidator.MaxLength);
        var overLimit = Text.OfLength(LoginRequestValidator.MaxLength + 1);

        _validator.TestValidate(new ChangePasswordRequest(atLimit, "b" + atLimit[1..], "b" + atLimit[1..]))
            .ShouldNotHaveAnyValidationErrors();

        var result = _validator.TestValidate(new ChangePasswordRequest(overLimit, "b" + overLimit[1..], "b" + overLimit[1..]));
        result.ShouldHaveValidationErrorFor(x => x.CurrentPassword);
        result.ShouldHaveValidationErrorFor(x => x.NewPassword);
    }
}
