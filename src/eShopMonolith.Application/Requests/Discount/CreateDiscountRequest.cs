using eShopMonolith.Domain.Enums;

namespace eShopMonolith.Application.Requests.Discount;

/// <summary>Creates an enabled discount. Dates are in UTC (the Web layer converts from the shop's time zone).</summary>
public sealed record CreateDiscountRequest(
    string Name,
    DiscountType Type,
    decimal Value,
    DiscountScope Scope,
    Guid TargetId,
    DateTime StartsAtUtc,
    DateTime? EndsAtUtc) : IDiscountRequest;
