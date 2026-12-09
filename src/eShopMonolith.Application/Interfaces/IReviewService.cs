using eShopMonolith.Application.Requests.Review;
using eShopMonolith.Application.Responses.Review;
using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Interfaces;

/// <summary>Only the signed-in customer's own reviews: someone else's review is "not found".</summary>
public interface IReviewService
{
    /// <summary>Whatever its status.</summary>
    Task<MyReviewResponse?> GetMyReviewAsync(string userId, Guid productId, CancellationToken cancellationToken = default);

    Task<Result<MyReviewResponse>> GetMyReviewByIdAsync(string userId, Guid reviewId, CancellationToken cancellationToken = default);

    Task<PagedResult<MyReviewResponse>> GetMyReviewsAsync(string userId, MyReviewListRequest request, CancellationToken cancellationToken = default);

    /// <summary>One per customer and product; only active products.</summary>
    Task<Result<Guid>> CreateAsync(string userId, Guid productId, ReviewRequest request, CancellationToken cancellationToken = default);

    /// <summary>It is moderated again.</summary>
    Task<Result> UpdateAsync(string userId, Guid reviewId, ReviewRequest request, CancellationToken cancellationToken = default);

    Task<Result> DeleteAsync(string userId, Guid reviewId, CancellationToken cancellationToken = default);
}
