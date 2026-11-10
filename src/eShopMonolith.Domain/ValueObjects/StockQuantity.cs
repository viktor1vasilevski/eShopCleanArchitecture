using eShopMonolith.Domain.Exceptions;
using eShopMonolith.Domain.Primitives;

namespace eShopMonolith.Domain.ValueObjects;

/// <summary>How many units are in stock. Never negative. Immutable: operations return a new instance.</summary>
/// <remarks>
/// There is deliberately no shared static <c>Zero</c> instance: EF Core tracks an owned value per owner,
/// so two products must never share the same instance.
/// </remarks>
public sealed class StockQuantity : ValueObject
{
    public int Value { get; }

    // Also used by EF Core when loading from the database (binds the "value" parameter to Value).
    private StockQuantity(int value) => Value = value;

    public static StockQuantity Create(int value)
    {
        if (value < 0)
            throw new DomainException(DomainErrorCodes.StockNegative, "Stock quantity cannot be negative.");

        return new StockQuantity(value);
    }

    public bool IsZero => Value == 0;

    public StockQuantity Add(int quantity)
    {
        EnsurePositive(quantity);
        if ((long)Value + quantity > int.MaxValue)
            throw new DomainException(DomainErrorCodes.StockTooLarge, "Stock quantity is too large.");

        return new StockQuantity(Value + quantity);
    }

    public StockQuantity Subtract(int quantity)
    {
        EnsurePositive(quantity);
        if (quantity > Value)
            throw new DomainException(DomainErrorCodes.StockInsufficient,
                $"Not enough stock: requested {quantity}, available {Value}.");

        return new StockQuantity(Value - quantity);
    }

    private static void EnsurePositive(int quantity)
    {
        if (quantity <= 0)
            throw new DomainException(DomainErrorCodes.StockQuantityNotPositive, "Quantity must be greater than zero.");
    }

    protected override IEnumerable<object?> GetEqualityComponents()
    {
        yield return Value;
    }

    public override string ToString() => Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
}
