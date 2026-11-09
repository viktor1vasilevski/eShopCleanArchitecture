using System.Globalization;
using eShopMonolith.Domain.Exceptions;
using eShopMonolith.Domain.Primitives;

namespace eShopMonolith.Domain.ValueObjects;

/// <summary>A product's price in the shop's single currency, with at most two decimal places.</summary>
public sealed class UnitPrice : ValueObject
{
    public const int DecimalPlaces = 2;

    /// <summary>A sanity limit that catches typos such as an extra zero or a missing decimal point.</summary>
    public const decimal MaxValue = 1_000_000m;

    public decimal Value { get; }

    // Also used by EF Core when loading from the database (binds the "value" parameter to Value).
    private UnitPrice(decimal value) => Value = value;

    public static UnitPrice Create(decimal value)
    {
        if (value <= 0)
            throw new DomainException(DomainErrorCodes.PriceNotPositive, "Price must be greater than zero.");
        if (value > MaxValue)
            throw new DomainException(DomainErrorCodes.PriceTooHigh,
                $"Price cannot be greater than {MaxValue.ToString("N0", CultureInfo.InvariantCulture)}.");
        if (decimal.Round(value, DecimalPlaces) != value)
            throw new DomainException(DomainErrorCodes.PriceTooManyDecimals,
                $"Price cannot have more than {DecimalPlaces} decimal places.");

        return new UnitPrice(value);
    }

    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Value;
    }

    public override string ToString() => Value.ToString("F2", CultureInfo.InvariantCulture);
}
