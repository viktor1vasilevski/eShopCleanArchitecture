using eShopMonolith.Application.Requests.Review;
using eShopMonolith.Application.Responses.Review;
using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Interfaces;

/// <summary>
/// A customer's own reviews. <c>userId</c> is the signed-in Identity user; every method acts only on that
/// customer's reviews – someone else's review is "not found".
/// </summary>
public interface IReviewService
{
    /// <summary>The customer's review of a product, whatever its status, or <c>null</c>.</summary>
    Task<MyReviewResponse?> GetMyReviewAsync(string userId, Guid productId, CancellationToken cancellationToken = default);

    Task<Result<MyReviewResponse>> GetMyReviewByIdAsync(string userId, Guid reviewId, CancellationToken cancellationToken = default);

    Task<PagedResult<MyReviewResponse>> GetMyReviewsAsync(string userId, MyReviewListRequest request, CancellationToken cancellationToken = default);

    /// <summary>Writes a review (pending moderation). One per customer and product; only active products.</summary>
    Task<Result<Guid>> CreateAsync(string userId, Guid productId, ReviewRequest request, CancellationToken cancellationToken = default);

    /// <summary>Edits the customer's review; it has to be moderated again.</summary>
    Task<Result> UpdateAsync(string userId, Guid reviewId, ReviewRequest request, CancellationToken cancellationToken = default);

    Task<Result> DeleteAsync(string userId, Guid reviewId, CancellationToken cancellationToken = default);
}
