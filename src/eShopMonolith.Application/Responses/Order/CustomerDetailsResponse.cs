using eShopMonolith.Application.Responses.Review;

namespace eShopMonolith.Application.Responses.Order;

/// <summary>
/// A customer for the admin: the summary (with the total numbers of orders and reviews) and the newest
/// <see cref="LatestCount"/> orders and reviews.
/// </summary>
public sealed record CustomerDetailsResponse(
    CustomerSummaryResponse Customer,
    IReadOnlyList<OrderSummaryResponse> Orders,
    IReadOnlyList<MyReviewResponse> Reviews)
{
    public const int LatestCount = 20;

    public bool HasMoreOrders => Customer.OrderCount > Orders.Count;

    public bool HasMoreReviews => Customer.ReviewCount > Reviews.Count;
}
