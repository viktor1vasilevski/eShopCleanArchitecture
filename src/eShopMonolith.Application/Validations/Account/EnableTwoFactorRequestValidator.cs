using eShopMonolith.Application.Requests.Account;
using FluentValidation;

namespace eShopMonolith.Application.Validations.Account;

public sealed class EnableTwoFactorRequestValidator : AbstractValidator<EnableTwoFactorRequest>
{
    public EnableTwoFactorRequestValidator()
    {
        RuleFor(x => x.Code)
            .NotEmpty().WithMessage("Enter the code from your authenticator app.")
            .Must(TwoFactorCodeRules.IsAuthenticatorCode)
            .WithMessage($"Enter the {TwoFactorCodeRules.AuthenticatorCodeLength}-digit code from your authenticator app.");
    }
}
