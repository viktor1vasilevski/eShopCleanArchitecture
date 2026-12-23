using eShopMonolith.Domain.Enums;

namespace eShopMonolith.Application.Requests.Order;

/// <summary>
/// The delivery address and the way to pay, chosen at checkout. What is bought comes from the basket, never
/// from the request.
/// </summary>
public sealed record CheckoutRequest(
    string FullName, string Street, string City, string PostalCode, string Country, string Phone, PaymentMethod PaymentMethod);
