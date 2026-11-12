using eShopMonolith.Application.Responses.Review;

namespace eShopMonolith.Application.Responses.Order;

public sealed record CustomerDetailsResponse(
    CustomerSummaryResponse Customer,
    IReadOnlyList<OrderSummaryResponse> Orders,
    IReadOnlyList<MyReviewResponse> Reviews);
