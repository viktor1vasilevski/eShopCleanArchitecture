using eShopMonolith.Domain.Enums;

namespace eShopMonolith.Application.Requests.Discount;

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
