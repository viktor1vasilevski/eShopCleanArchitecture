namespace eShopMonolith.Application.Responses.Order;

public sealed record DeliveryAddressResponse(string FullName, string Street, string City, string PostalCode, string Country, string Phone);
