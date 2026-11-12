using eShopMonolith.Application.Requests.Shared;

namespace eShopMonolith.Application.Requests.Review;

/// <summary>The current customer's reviews, newest first.</summary>
public sealed record MyReviewListRequest : PagedRequest;
