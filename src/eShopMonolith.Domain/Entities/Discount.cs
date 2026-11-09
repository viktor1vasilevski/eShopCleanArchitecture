using System.Globalization;
using eShopMonolith.Domain.Enums;
using eShopMonolith.Domain.Exceptions;
using eShopMonolith.Domain.Primitives;
using eShopMonolith.Domain.ValueObjects;

namespace eShopMonolith.Domain.Entities;

/// <summary>
/// A price reduction for one product or for every product of a category, valid in a date range. The target is a real
/// navigation (<see cref="Product"/> or <see cref="Category"/>). The discount only knows its own rule; which of several
/// discounts wins is decided by <see cref="Services.PriceCalculator"/>. Its status is computed from the dates:
/// <code>
///            StartsAtUtc            EndsAtUtc (optional)
/// Scheduled ─────►│◄──── Active ────►│◄──── Expired
///                 (start inclusive)  (end exclusive)
///
/// Disable() ──► Disabled (whatever the dates say) ──Enable()──► back to the status the dates give
/// </code>
/// </summary>
public sealed class Discount : Entity
{
    /// <summary>A sanity limit that catches typos such as 100 % (free) or an extra zero.</summary>
    public const int MaxPercentage = 90;

    public DiscountName Name { get; private set; } = null!;
    public DiscountType Type { get; private set; }

    /// <summary>The percentage (1–90) or the amount off per unit, depending on <see cref="Type"/>.</summary>
    public decimal Value { get; private set; }

    public DiscountScope Scope { get; private set; }

    /// <summary>Set only when <see cref="Scope"/> is <see cref="DiscountScope.Product"/>.</summary>
    public Guid? ProductId { get; private set; }
    public Product? Product { get; private set; }

    /// <summary>Set only when <see cref="Scope"/> is <see cref="DiscountScope.Category"/>.</summary>
    public Guid? CategoryId { get; private set; }
    public Category? Category { get; private set; }

    public DateTime StartsAtUtc { get; private set; }

    /// <summary><c>null</c> = no end date.</summary>
    public DateTime? EndsAtUtc { get; private set; }

    public bool IsEnabled { get; private set; }

    /// <summary>Short text for the price badge, e.g. "-20%" or "-200.00".</summary>
    public string Label => FormatLabel(Type, Value);

    // For EF Core only.
    private Discount() { }

    /// <summary>Creates an enabled discount for <b>either</b> a product <b>or</b> a category.</summary>
    public static Discount Create(
        string name, DiscountType type, decimal value, Product? product, Category? category, DateTime startsAtUtc, DateTime? endsAtUtc)
    {
        var discount = new Discount { IsEnabled = true };
        discount.Update(name, type, value, product, category, startsAtUtc, endsAtUtc);
        return discount;
    }

    /// <summary>Changes everything except the enabled flag. Orders placed earlier keep their own copy of the discount.</summary>
    public void Update(
        string name, DiscountType type, decimal value, Product? product, Category? category, DateTime startsAtUtc, DateTime? endsAtUtc)
    {
        ValidateValue(type, value);
        if ((product is null) == (category is null))
            throw new DomainException(DomainErrorCodes.DiscountTargetRequired, "Choose either a product or a category.");
        if (endsAtUtc is { } end && end <= startsAtUtc)
            throw new DomainException(DomainErrorCodes.DiscountDatesInvalid, "The end must be after the start.");

        Name = DiscountName.Create(name);
        Type = type;
        Value = value;
        Scope = product is not null ? DiscountScope.Product : DiscountScope.Category;
        Product = product;
        ProductId = product?.Id;
        Category = category;
        CategoryId = category?.Id;
        StartsAtUtc = startsAtUtc;
        EndsAtUtc = endsAtUtc;
    }

    public void Enable() => IsEnabled = true;

    public void Disable() => IsEnabled = false;

    /// <summary>Whether the discount lowers prices at <paramref name="utcNow"/>: enabled, start inclusive, end exclusive.</summary>
    public bool IsActiveAt(DateTime utcNow) => GetStatus(utcNow) == DiscountStatus.Active;

    public DiscountStatus GetStatus(DateTime utcNow)
    {
        if (!IsEnabled)
            return DiscountStatus.Disabled;
        if (utcNow < StartsAtUtc)
            return DiscountStatus.Scheduled;
        if (EndsAtUtc is { } end && utcNow >= end)
            return DiscountStatus.Expired;

        return DiscountStatus.Active;
    }

    /// <summary>Whether the discount is meant for this product (directly or through its category). Ignores the dates.</summary>
    public bool AppliesTo(Guid productId, Guid categoryId) => Scope switch
    {
        DiscountScope.Product => ProductId == productId,
        DiscountScope.Category => CategoryId == categoryId,
        _ => false,
    };

    /// <summary>
    /// How much this discount takes off one unit of <paramref name="listPrice"/>, rounded to cents.
    /// <c>null</c> if it cannot be applied because the price would drop below 0.01
    /// (e.g. 500 off a category that also has a 300 product): that product keeps its normal price.
    /// </summary>
    public decimal? AmountOff(decimal listPrice)
    {
        var amount = Type switch
        {
            DiscountType.Percentage => decimal.Round(listPrice * Value / 100m, UnitPrice.DecimalPlaces, MidpointRounding.AwayFromZero),
            _ => Value,
        };

        const decimal minimumPrice = 0.01m;
        return amount > 0 && listPrice - amount >= minimumPrice ? amount : null;
    }

    /// <summary>Same text as <see cref="Label"/>, for a type and value that are not (yet) a discount.</summary>
    public static string FormatLabel(DiscountType type, decimal value) => type == DiscountType.Percentage
        ? string.Create(CultureInfo.InvariantCulture, $"-{value:0}%")
        : string.Create(CultureInfo.InvariantCulture, $"-{value:N2}");

    private static void ValidateValue(DiscountType type, decimal value)
    {
        switch (type)
        {
            case DiscountType.Percentage:
                if (value < 1 || value > MaxPercentage || decimal.Truncate(value) != value)
                    throw new DomainException(DomainErrorCodes.DiscountValueInvalid,
                        $"The percentage must be a whole number from 1 to {MaxPercentage}.");
                break;

            case DiscountType.FixedAmount:
                // Same limits as a price: positive, at most 2 decimals, at most UnitPrice.MaxValue.
                if (value <= 0 || value > UnitPrice.MaxValue || decimal.Round(value, UnitPrice.DecimalPlaces) != value)
                    throw new DomainException(DomainErrorCodes.DiscountValueInvalid,
                        string.Create(CultureInfo.InvariantCulture,
                            $"The amount must be greater than zero, at most {UnitPrice.MaxValue:N0}, with at most {UnitPrice.DecimalPlaces} decimal places."));
                break;

            default:
                throw new DomainException(DomainErrorCodes.DiscountTypeInvalid, "Choose a percentage or a fixed amount.");
        }
    }
}
