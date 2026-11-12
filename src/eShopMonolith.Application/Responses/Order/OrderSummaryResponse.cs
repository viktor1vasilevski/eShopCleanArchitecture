using eShopMonolith.Domain.Enums;

namespace eShopMonolith.Application.Responses.Order;

/// <summary>An order in a list.</summary>
/// <param name="CustomerUserId">The customer's Identity user id; <c>null</c> if the customer deleted their account.</param>
public sealed record OrderSummaryResponse(
    Guid Id,
    string Number,
    DateTime PlacedAtUtc,
    OrderStatus Status,
    decimal Total,
    int ItemCount,
    string? CustomerUserId,
    string RecipientName);
