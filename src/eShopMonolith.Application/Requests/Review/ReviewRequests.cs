using eShopMonolith.Application.Requests.Shared;
using eShopMonolith.Domain.Enums;

namespace eShopMonolith.Application.Requests.Review;

/// <summary>The content a customer writes; used both to create and to edit a review.</summary>
public sealed record ReviewRequest(int Rating, string? Title, string Text);

/// <param name="Reason">Optional; shown to the author.</param>
/// <param name="ConcurrencyToken">The version the admin was looking at (see <c>ReviewModerationItemResponse</c>).</param>
public sealed record RejectReviewRequest(string? Reason, string ConcurrencyToken);

/// <summary>Approved reviews of one product, newest first.</summary>
public sealed record ProductReviewListRequest : PagedRequest
{
    public const int DefaultReviewsPerPage = 10;

    public required Guid ProductId { get; init; }

    public ProductReviewListRequest() => PageSize = DefaultReviewsPerPage;
}

/// <summary>The current customer's reviews, newest first.</summary>
public sealed record MyReviewListRequest : PagedRequest;

/// <summary>Reviews for the admin. <see cref="PagedRequest.Search"/> matches the author, title or text.</summary>
public sealed record ReviewModerationListRequest : PagedRequest
{
    /// <summary><c>null</c> = all statuses.</summary>
    public ReviewStatus? Status { get; init; }
}
