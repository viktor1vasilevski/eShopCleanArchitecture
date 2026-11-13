using eShopMonolith.Application.Requests.Account;
using FluentValidation;

namespace eShopMonolith.Application.Validations.Account;

public sealed class TwoFactorSignInRequestValidator : AbstractValidator<TwoFactorSignInRequest>
{
    public TwoFactorSignInRequestValidator()
    {
        RuleFor(x => x.Code)
            .NotEmpty().WithMessage("Enter the code.")
            .MaximumLength(TwoFactorCodeRules.RecoveryCodeMaxLength).WithMessage("This is not a valid code.");

        RuleFor(x => x.Code)
            .Must(TwoFactorCodeRules.IsAuthenticatorCode)
            .When(x => !x.IsRecoveryCode && !string.IsNullOrWhiteSpace(x.Code))
            .WithMessage($"Enter the {TwoFactorCodeRules.AuthenticatorCodeLength}-digit code from your authenticator app.");
    }
}
