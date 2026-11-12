using eShopMonolith.Domain.ValueObjects;
using FluentValidation;

namespace eShopMonolith.Application.Validations.Account;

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
