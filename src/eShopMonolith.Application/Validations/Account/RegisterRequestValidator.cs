using eShopMonolith.Application.Requests.Account;
using FluentValidation;

namespace eShopMonolith.Application.Validations.Account;

/// <summary>Shape checks; the password policy itself is enforced by ASP.NET Core Identity.</summary>
public sealed class RegisterRequestValidator : AbstractValidator<RegisterRequest>
{
    public RegisterRequestValidator()
    {
        RuleFor(x => x.DisplayName).ValidDisplayName();

        RuleFor(x => x.Email)
            .NotEmpty().WithMessage("Email is required.")
            .EmailAddress().WithMessage("Enter a valid email address.")
            .MaximumLength(LoginRequestValidator.MaxLength);

        RuleFor(x => x.Password)
            .NotEmpty().WithMessage("Password is required.")
            .MaximumLength(LoginRequestValidator.MaxLength);

        RuleFor(x => x.ConfirmPassword)
            .Equal(x => x.Password).WithMessage("The passwords do not match.");
    }
}
