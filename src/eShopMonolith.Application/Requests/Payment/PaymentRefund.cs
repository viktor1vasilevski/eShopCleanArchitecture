namespace eShopMonolith.Application.Requests.Payment;

/// <param name="PaymentId">The same id always means the same refund.</param>
public sealed record PaymentRefund(Guid PaymentId, string CaptureReference, decimal Amount, string Currency);
