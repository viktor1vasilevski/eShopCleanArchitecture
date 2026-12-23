namespace eShopMonolith.Application.Requests.Payment;

/// <summary>Where the provider sends the customer after approving, or giving up.</summary>
public sealed record PaymentReturnLinks(Uri Approved, Uri Cancelled);
