using eShopMonolith.Domain.Exceptions;
using eShopMonolith.Domain.Helpers;
using eShopMonolith.Domain.Primitives;

namespace eShopMonolith.Domain.ValueObjects;

/// <summary>A category's name: required, trimmed, at most <see cref="MaxLength"/> characters.</summary>
public sealed class CategoryName : ValueObject
{
    public const int MaxLength = 100;

    public string Value { get; }

    // Also used by EF Core when loading from the database (binds the "value" parameter to Value).
    private CategoryName(string value) => Value = value;

    public static CategoryName Create(string? value) =>
        new(DomainGuard.RequiredText(
            value, MaxLength, DomainErrorCodes.CategoryNameRequired, DomainErrorCodes.CategoryNameTooLong, "Category name"));

    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Value;
    }

    public override string ToString() => Value;
}
