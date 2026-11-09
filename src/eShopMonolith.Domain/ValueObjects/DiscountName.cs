using eShopMonolith.Domain.Exceptions;
using eShopMonolith.Domain.Helpers;
using eShopMonolith.Domain.Primitives;

namespace eShopMonolith.Domain.ValueObjects;

/// <summary>The name of a discount (e.g. "Winter sale"). Customers see it next to the price and on their order.</summary>
public sealed class DiscountName : ValueObject
{
    public const int MaxLength = 100;

    public string Value { get; }

    // Also used by EF Core when loading from the database (binds the "value" parameter to Value).
    private DiscountName(string value) => Value = value;

    public static DiscountName Create(string? value) =>
        new(DomainGuard.RequiredText(
            value, MaxLength, DomainErrorCodes.DiscountNameRequired, DomainErrorCodes.DiscountNameTooLong, "Discount name"));

    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Value;
    }

    public override string ToString() => Value;
}
