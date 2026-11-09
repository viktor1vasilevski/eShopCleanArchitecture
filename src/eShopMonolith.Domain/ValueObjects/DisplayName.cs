using eShopMonolith.Domain.Exceptions;
using eShopMonolith.Domain.Primitives;

namespace eShopMonolith.Domain.ValueObjects;

/// <summary>
/// The public name of a customer, shown next to their reviews. Chosen by the customer; the e-mail address is never shown.
/// </summary>
public sealed class DisplayName : ValueObject
{
    public const int MinLength = 2;
    public const int MaxLength = 50;

    public string Value { get; }

    // Also used by EF Core when loading from the database (binds the "value" parameter to Value).
    private DisplayName(string value) => Value = value;

    public static DisplayName Create(string? value)
    {
        // Collapse inner runs of whitespace too, so "A    B" and "A B" are the same name.
        var normalized = string.Join(' ', (value ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        if (normalized.Length == 0)
            throw new DomainException(DomainErrorCodes.DisplayNameRequired, "Display name is required.");
        if (normalized.Length < MinLength)
            throw new DomainException(DomainErrorCodes.DisplayNameTooShort, $"Display name must be at least {MinLength} characters long.");
        if (normalized.Length > MaxLength)
            throw new DomainException(DomainErrorCodes.DisplayNameTooLong, $"Display name cannot be longer than {MaxLength} characters.");

        return new DisplayName(normalized);
    }

    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Value;
    }

    public override string ToString() => Value;
}
