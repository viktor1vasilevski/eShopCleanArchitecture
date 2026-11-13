using eShopMonolith.Application.Requests.Account;
using FluentValidation;

namespace eShopMonolith.Application.Validations.Account;

public sealed class ForgotPasswordRequestValidator : AbstractValidator<ForgotPasswordRequest>
{
    public ForgotPasswordRequestValidator()
    {
        RuleFor(x => x.Email)
            .NotEmpty().WithMessage("Email is required.")
            .EmailAddress().WithMessage("Enter a valid email address.")
            .MaximumLength(LoginRequestValidator.MaxLength);
    }
}
