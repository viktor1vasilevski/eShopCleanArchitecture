using eShopMonolith.Application.Requests.Account;
using FluentValidation;

namespace eShopMonolith.Application.Validations.Account;

/// <summary>Shape checks; the password policy itself is enforced by ASP.NET Core Identity.</summary>
public sealed class ResetPasswordRequestValidator : AbstractValidator<ResetPasswordRequest>
{
    public ResetPasswordRequestValidator()
    {
        RuleFor(x => x.UserId).ValidLinkUserId();
        RuleFor(x => x.Token).ValidLinkToken();

        RuleFor(x => x.NewPassword)
            .NotEmpty().WithMessage("New password is required.")
            .MaximumLength(LoginRequestValidator.MaxLength);

        RuleFor(x => x.ConfirmNewPassword)
            .Equal(x => x.NewPassword).WithMessage("The new passwords do not match.");
    }
}
