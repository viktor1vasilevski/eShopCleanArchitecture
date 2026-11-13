using eShopMonolith.Application.Requests.Account;
using eShopMonolith.Application.Validations.Account;
using FluentValidation.TestHelper;

namespace eShopMonolith.Application.Tests.Validations;

/// <summary>Forgot password, confirm e-mail and reset password: the requests around the account e-mails.</summary>
public sealed class AccountLinkRequestValidatorTests
{
    private const string BrokenLink = "This link is incomplete. Open the link from the e-mail again.";
    private static readonly ResetPasswordRequest ValidReset = new("user-1", "token-1", "New-1!aa", "New-1!aa");

    [Fact]
    public void Forgot_password_needs_a_valid_email()
    {
        var validator = new ForgotPasswordRequestValidator();

        validator.TestValidate(new ForgotPasswordRequest("ana@test.local")).ShouldNotHaveAnyValidationErrors();
        validator.TestValidate(new ForgotPasswordRequest("")).ShouldHaveValidationErrorFor(x => x.Email).WithErrorMessage("Email is required.");
        validator.TestValidate(new ForgotPasswordRequest("not-an-address"))
            .ShouldHaveValidationErrorFor(x => x.Email).WithErrorMessage("Enter a valid email address.");
    }

    [Fact]
    public void Confirm_email_needs_the_user_id_and_the_token()
    {
        var validator = new ConfirmEmailRequestValidator();

        validator.TestValidate(new ConfirmEmailRequest("user-1", "token-1")).ShouldNotHaveAnyValidationErrors();
        var result = validator.TestValidate(new ConfirmEmailRequest("", ""));
        result.ShouldHaveValidationErrorFor(x => x.UserId).WithErrorMessage(BrokenLink);
        result.ShouldHaveValidationErrorFor(x => x.Token).WithErrorMessage(BrokenLink);
    }

    [Fact]
    public void A_token_far_longer_than_any_real_one_is_refused() =>
        new ConfirmEmailRequestValidator().TestValidate(new ConfirmEmailRequest("user-1", Text.OfLength(2001)))
            .ShouldHaveValidationErrorFor(x => x.Token).WithErrorMessage(BrokenLink);

    [Fact]
    public void A_valid_reset_passes() =>
        new ResetPasswordRequestValidator().TestValidate(ValidReset).ShouldNotHaveAnyValidationErrors();

    [Fact]
    public void A_reset_needs_the_link_and_a_confirmed_new_password()
    {
        var result = new ResetPasswordRequestValidator().TestValidate(new ResetPasswordRequest("", "", "", "x"));

        result.ShouldHaveValidationErrorFor(x => x.UserId).WithErrorMessage(BrokenLink);
        result.ShouldHaveValidationErrorFor(x => x.Token).WithErrorMessage(BrokenLink);
        result.ShouldHaveValidationErrorFor(x => x.NewPassword).WithErrorMessage("New password is required.");
        result.ShouldHaveValidationErrorFor(x => x.ConfirmNewPassword).WithErrorMessage("The new passwords do not match.");
    }
}
