using eShopMonolith.Domain.Enums;

namespace eShopMonolith.Application.Responses.Order;

/// <summary>
/// The online payment of an order. Also what the MCP tools return: the address where it can be paid stays out.
/// </summary>
/// <param name="DeclinedCards">Many of them can mean that somebody tries stolen cards.</param>
/// <param name="TransactionId">The provider's id of the money taken; the admin finds the payment there by it.</param>
public sealed record OrderPaymentResponse(
    Guid Id,
    string Provider,
    PaymentChannel Channel,
    int DeclinedCards,
    PaymentStatus Status,
    string? TransactionId,
    DateTime? CompletedAtUtc,
    DateTime? RefundedAtUtc);
