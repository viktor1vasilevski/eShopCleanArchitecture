using eShopMonolith.Domain.Enums;

namespace eShopMonolith.Application.Requests.Discount;

/// <summary>The fields shared by creating and updating a discount, so both are validated by the same rules.</summary>
public interface IDiscountRequest
{
    string Name { get; }
    DiscountType Type { get; }

    /// <summary>The percentage (whole number) or the amount off per unit, depending on <see cref="Type"/>.</summary>
    decimal Value { get; }

    DiscountScope Scope { get; }

    /// <summary>The product or the category, depending on <see cref="Scope"/>.</summary>
    Guid TargetId { get; }

    DateTime StartsAtUtc { get; }

    /// <summary><c>null</c> = no end date.</summary>
    DateTime? EndsAtUtc { get; }
}
