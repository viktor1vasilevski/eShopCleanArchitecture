using eShopMonolith.Application.Requests.Account;
using eShopMonolith.Domain.ValueObjects;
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

public sealed class ChangeDisplayNameRequestValidator : AbstractValidator<ChangeDisplayNameRequest>
{
    public ChangeDisplayNameRequestValidator()
    {
        RuleFor(x => x.DisplayName).ValidDisplayName();
    }
}

public sealed class DeleteAccountRequestValidator : AbstractValidator<DeleteAccountRequest>
{
    public DeleteAccountRequestValidator()
    {
        RuleFor(x => x.Password)
            .NotEmpty().WithMessage("Enter your password to confirm.")
            .MaximumLength(LoginRequestValidator.MaxLength);
    }
}

internal static class DisplayNameRuleExtensions
{
    /// <summary>The same limits as <see cref="DisplayName"/>, measured after trimming, as the domain does.</summary>
    public static IRuleBuilderOptions<T, string> ValidDisplayName<T>(this IRuleBuilder<T, string> rule) =>
        rule
            .Must(v => !string.IsNullOrWhiteSpace(v)).WithMessage("Display name is required.")
            .Must(v => string.IsNullOrWhiteSpace(v) || v.Trim().Length >= DisplayName.MinLength)
                .WithMessage($"Display name must be at least {DisplayName.MinLength} characters long.")
            .Must(v => v is null || v.Trim().Length <= DisplayName.MaxLength)
                .WithMessage($"Display name cannot be longer than {DisplayName.MaxLength} characters.");
}
