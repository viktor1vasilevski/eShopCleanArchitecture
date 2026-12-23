namespace eShopMonolith.Application.Responses.Payment;

/// <summary>What the provider says about a purchase.</summary>
/// <param name="CaptureReference">The money taken; present when <see cref="ProviderPaymentStatus.Completed"/>.</param>
/// <param name="Amount">What was really taken: the shop compares it with the order.</param>
public sealed record ProviderPayment(ProviderPaymentStatus Status, string? CaptureReference, decimal Amount, string Currency);
