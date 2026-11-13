using eShopMonolith.Application.Requests.Account;
using eShopMonolith.Application.Validations.Account;
using FluentValidation.TestHelper;

namespace eShopMonolith.Application.Tests.Validations;

public sealed class TwoFactorRequestValidatorTests
{
    private const string NotSixDigits = "Enter the 6-digit code from your authenticator app.";

    [Theory]
    [InlineData("123456")]
    [InlineData("123 456")]
    [InlineData(" 123-456 ")]
    public void An_app_code_may_be_typed_with_spaces_or_a_dash(string code)
    {
        Assert.True(TwoFactorCodeRules.IsAuthenticatorCode(code));
        new EnableTwoFactorRequestValidator().TestValidate(new EnableTwoFactorRequest(code)).ShouldNotHaveAnyValidationErrors();
    }

    [Theory]
    [InlineData("12345")]
    [InlineData("1234567")]
    [InlineData("12345a")]
    public void An_app_code_has_exactly_six_digits(string code) =>
        new EnableTwoFactorRequestValidator().TestValidate(new EnableTwoFactorRequest(code))
            .ShouldHaveValidationErrorFor(x => x.Code).WithErrorMessage(NotSixDigits);

    [Fact]
    public void A_recovery_code_keeps_its_dash_but_loses_spaces()
    {
        // Identity stores recovery codes as "ABCDE-FGHIJ" and compares them exactly.
        Assert.Equal("ABCDE-FGHIJ", TwoFactorCodeRules.NormalizeRecoveryCode(" ABCDE-FGHIJ "));
        Assert.Equal("123456", TwoFactorCodeRules.Normalize("123-456"));
    }

    [Fact]
    public void The_sign_in_step_checks_the_shape_only_of_app_codes()
    {
        var validator = new TwoFactorSignInRequestValidator();

        validator.TestValidate(new TwoFactorSignInRequest("ABCDE-FGHIJ", false, IsRecoveryCode: true)).ShouldNotHaveAnyValidationErrors();
        validator.TestValidate(new TwoFactorSignInRequest("ABCDE-FGHIJ", false, IsRecoveryCode: false))
            .ShouldHaveValidationErrorFor(x => x.Code).WithErrorMessage(NotSixDigits);
        validator.TestValidate(new TwoFactorSignInRequest("", false, IsRecoveryCode: true))
            .ShouldHaveValidationErrorFor(x => x.Code).WithErrorMessage("Enter the code.");
    }
}
