using System.Globalization;
using eShopMonolith.Domain.Exceptions;
using eShopMonolith.Domain.Primitives;

namespace eShopMonolith.Domain.ValueObjects;

/// <summary>A star rating from 1 to 5.</summary>
public sealed class Rating : ValueObject
{
    public const int Min = 1;
    public const int Max = 5;

    public int Value { get; }

    // Also used by EF Core when loading from the database (binds the "value" parameter to Value).
    private Rating(int value) => Value = value;

    public static Rating Create(int value) =>
        value is < Min or > Max
            ? throw new DomainException(DomainErrorCodes.RatingOutOfRange, $"Rating must be between {Min} and {Max}.")
            : new Rating(value);

    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Value;
    }

    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);
}
