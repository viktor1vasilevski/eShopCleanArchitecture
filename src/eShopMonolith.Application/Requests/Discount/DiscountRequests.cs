using eShopMonolith.Application.Requests.Shared;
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

/// <summary>Creates an enabled discount. Dates are in UTC (the Web layer converts from the shop's time zone).</summary>
public sealed record CreateDiscountRequest(
    string Name,
    DiscountType Type,
    decimal Value,
    DiscountScope Scope,
    Guid TargetId,
    DateTime StartsAtUtc,
    DateTime? EndsAtUtc) : IDiscountRequest;

/// <param name="ConcurrencyToken">The value from <c>DiscountResponse.ConcurrencyToken</c> when the edit form was opened.</param>
public sealed record UpdateDiscountRequest(
    string Name,
    DiscountType Type,
    decimal Value,
    DiscountScope Scope,
    Guid TargetId,
    DateTime StartsAtUtc,
    DateTime? EndsAtUtc,
    string ConcurrencyToken) : IDiscountRequest;

/// <summary>Discounts for the admin, newest start first. <see cref="PagedRequest.Search"/> matches the discount name.</summary>
public sealed record DiscountListRequest : PagedRequest
{
    /// <summary><c>null</c> = any status.</summary>
    public DiscountStatus? Status { get; init; }
}
