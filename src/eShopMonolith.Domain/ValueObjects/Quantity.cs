using System.Globalization;
using eShopMonolith.Domain.Exceptions;
using eShopMonolith.Domain.Primitives;

namespace eShopMonolith.Domain.ValueObjects;

/// <summary>How many units of one product a customer wants (in the basket or on an order line).</summary>
public sealed class Quantity : ValueObject
{
    public const int Min = 1;
    public const int Max = 99;

    public int Value { get; }

    // Also used by EF Core when loading from the database (binds the "value" parameter to Value).
    private Quantity(int value) => Value = value;

    public static Quantity Create(int value) =>
        value switch
        {
            < Min => throw new DomainException(DomainErrorCodes.QuantityNotPositive, "Quantity must be at least 1."),
            > Max => throw new DomainException(DomainErrorCodes.QuantityTooLarge, $"You can order at most {Max} of one product."),
            _ => new Quantity(value),
        };

    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Value;
    }

    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);
}
