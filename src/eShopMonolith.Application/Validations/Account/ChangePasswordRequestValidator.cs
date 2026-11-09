using eShopMonolith.Application.Requests.Account;
using FluentValidation;

namespace eShopMonolith.Application.Validations.Account;

/// <summary>
/// Shape checks only. The password policy itself (length, character classes) is enforced by
/// ASP.NET Core Identity, so it is configured in a single place.
/// </summary>
public sealed class ChangePasswordRequestValidator : AbstractValidator<ChangePasswordRequest>
{
    public ChangePasswordRequestValidator()
    {
        RuleFor(x => x.CurrentPassword)
            .NotEmpty().WithMessage("Current password is required.")
            .MaximumLength(LoginRequestValidator.MaxLength);

        RuleFor(x => x.NewPassword)
            .NotEmpty().WithMessage("New password is required.")
            .MaximumLength(LoginRequestValidator.MaxLength)
            .NotEqual(x => x.CurrentPassword).WithMessage("The new password must be different from the current one.");

        RuleFor(x => x.ConfirmNewPassword)
            .Equal(x => x.NewPassword).WithMessage("The new passwords do not match.");
    }
}
