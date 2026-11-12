using eShopMonolith.Application.Requests.Account;
using FluentValidation;

namespace eShopMonolith.Application.Validations.Account;

public sealed class DeleteAccountRequestValidator : AbstractValidator<DeleteAccountRequest>
{
    public DeleteAccountRequestValidator()
    {
        RuleFor(x => x.Password)
            .NotEmpty().WithMessage("Enter your password to confirm.")
            .MaximumLength(LoginRequestValidator.MaxLength);
    }
}
