using eShopMonolith.Application.Requests.Account;
using eShopMonolith.Application.Requests.Review;
using eShopMonolith.Application.Responses.Review;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Entities;

namespace eShopMonolith.Application.Interfaces;

/// <summary>
/// The generic repository for reviews plus what needs EF Core directly: the shadow <c>RowVersion</c> used so the
/// admin approves exactly what they read (same pattern as <see cref="IProductRepository"/>).
/// </summary>
public interface IReviewRepository : IRepository<Review>
{
    /// <summary>The admin's list, oldest first, with a concurrency token per review.</summary>
    Task<PagedResult<ReviewModerationItemResponse>> GetModerationPagedAsync(
        ReviewModerationListRequest request, CancellationToken cancellationToken = default);

    /// <summary>Returns <c>false</c> if <paramref name="concurrencyToken"/> is not a valid token.</summary>
    bool TrySetConcurrencyToken(Review review, string concurrencyToken);
}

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

/// <summary>Public, read-only: only approved reviews. The rating summary is part of the catalog responses.</summary>
public interface IReviewQueryService
{
    Task<PagedResult<ReviewResponse>> GetApprovedAsync(ProductReviewListRequest request, CancellationToken cancellationToken = default);
}

/// <summary>The customer's own data that is not about signing in.</summary>
public interface ICustomerService
{
    /// <summary>
    /// Changes the display name. Stored once on <see cref="Customer"/>, so every review shows the new name at once –
    /// eShopAzure had to update a copy on every review.
    /// </summary>
    Task<Result> ChangeDisplayNameAsync(string userId, ChangeDisplayNameRequest request, CancellationToken cancellationToken = default);
}
