using eShopMonolith.Domain.Exceptions;
using eShopMonolith.Domain.Helpers;
using eShopMonolith.Domain.Primitives;

namespace eShopMonolith.Domain.ValueObjects;

/// <summary>A product's name: required, trimmed, at most <see cref="MaxLength"/> characters.</summary>
public sealed class ProductName : ValueObject
{
    public const int MaxLength = 200;

    public string Value { get; }

    // Also used by EF Core when loading from the database (binds the "value" parameter to Value).
    private ProductName(string value) => Value = value;

    public static ProductName Create(string? value) =>
        new(DomainGuard.RequiredText(
            value, MaxLength, DomainErrorCodes.ProductNameRequired, DomainErrorCodes.ProductNameTooLong, "Product name"));

    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Value;
    }

    public override string ToString() => Value;
}
