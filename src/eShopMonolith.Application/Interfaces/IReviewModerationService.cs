using eShopMonolith.Application.Requests.Review;
using eShopMonolith.Application.Responses.Review;
using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Interfaces;

/// <summary>The admin's view of all reviews.</summary>
public interface IReviewModerationService
{
    Task<PagedResult<ReviewModerationItemResponse>> GetPagedAsync(ReviewModerationListRequest request, CancellationToken cancellationToken = default);

    /// <summary>Approves the review, unless it changed since <paramref name="concurrencyToken"/> was read.</summary>
    Task<Result> ApproveAsync(Guid reviewId, string concurrencyToken, CancellationToken cancellationToken = default);

    Task<Result> RejectAsync(Guid reviewId, RejectReviewRequest request, CancellationToken cancellationToken = default);

    Task<Result> DeleteAsync(Guid reviewId, CancellationToken cancellationToken = default);

    Task<int> CountPendingAsync(CancellationToken cancellationToken = default);
}
