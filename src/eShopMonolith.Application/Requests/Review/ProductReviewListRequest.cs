using eShopMonolith.Application.Requests.Shared;

namespace eShopMonolith.Application.Requests.Review;

/// <summary>Approved reviews of one product, newest first.</summary>
public sealed record ProductReviewListRequest : PagedRequest
{
    public const int DefaultReviewsPerPage = 10;

    public required Guid ProductId { get; init; }

    public ProductReviewListRequest() => PageSize = DefaultReviewsPerPage;
}
