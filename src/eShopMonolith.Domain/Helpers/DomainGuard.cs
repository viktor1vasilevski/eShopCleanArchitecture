using eShopMonolith.Domain.Exceptions;

namespace eShopMonolith.Domain.Helpers;

internal static class DomainGuard
{
    /// <summary>Trims optional free text; blank becomes <c>null</c> so "no value" is stored one way only.</summary>
    public static string? OptionalText(string? value, int maxLength, string errorCode, string fieldName)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed))
            return null;

        if (trimmed.Length > maxLength)
            throw new DomainException(errorCode, $"{fieldName} cannot be longer than {maxLength} characters.");

        return trimmed;
    }

    /// <summary>Trims required text and checks its length.</summary>
    public static string RequiredText(
        string? value, int maxLength, string requiredCode, string tooLongCode, string fieldName)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed))
            throw new DomainException(requiredCode, $"{fieldName} is required.");
        if (trimmed.Length > maxLength)
            throw new DomainException(tooLongCode, $"{fieldName} cannot be longer than {maxLength} characters.");

        return trimmed;
    }
}
