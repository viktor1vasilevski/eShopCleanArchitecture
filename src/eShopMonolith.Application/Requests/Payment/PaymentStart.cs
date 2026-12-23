namespace eShopMonolith.Application.Requests.Payment;

/// <param name="PaymentId">The same id always means the same purchase.</param>
/// <param name="OrderNumber">What the customer sees on the provider's page.</param>
public sealed record PaymentStart(Guid PaymentId, string OrderNumber, decimal Amount, string Currency, PaymentReturnLinks Links);
