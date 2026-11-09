using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Constants;

public static class DiscountErrors
{
    public static readonly Error NotFound = new("Discount.NotFound", "The discount was not found.");
}
