using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Constants;

public static class CustomerErrors
{
    public static readonly Error NotFound = new("Customer.NotFound", "The customer was not found.");
}
