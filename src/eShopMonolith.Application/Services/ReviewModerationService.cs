using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Helpers;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Review;
using eShopMonolith.Application.Responses.Review;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Application.Validations;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Enums;
using FluentValidation;

namespace eShopMonolith.Application.Services;

internal sealed class ReviewModerationService(
    IReviewRepository reviews,
    IUnitOfWork unitOfWork,
    IValidator<RejectReviewRequest> rejectValidator) : IReviewModerationService
{
    public Task<PagedResult<ReviewModerationItemResponse>> GetPagedAsync(
        ReviewModerationListRequest request, CancellationToken cancellationToken = default) =>
        reviews.GetModerationPagedAsync(request, cancellationToken);

    public Task<Result> ApproveAsync(Guid reviewId, string concurrencyToken, CancellationToken cancellationToken = default) =>
        ChangeAsync(reviewId, concurrencyToken, review => review.Approve(), cancellationToken);

    public async Task<Result> RejectAsync(Guid reviewId, RejectReviewRequest request, CancellationToken cancellationToken = default)
    {
        if (await rejectValidator.CheckAsync(request, cancellationToken) is { } invalid)
            return Result.Failure(invalid);

        return await ChangeAsync(reviewId, request.ConcurrencyToken, review => review.Reject(request.Reason), cancellationToken);
    }

    public async Task<Result> DeleteAsync(Guid reviewId, CancellationToken cancellationToken = default)
    {
        var review = await reviews.GetByIdAsync(reviewId, cancellationToken);
        if (review is null)
            return Result.Failure(ReviewErrors.NotFound);

        reviews.Remove(review);
        return await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public Task<int> CountPendingAsync(CancellationToken cancellationToken = default) =>
        reviews.CountAsync(r => r.Status == ReviewStatus.Pending, cancellationToken);

    /// <summary>
    /// The token makes sure the admin approves what they actually read: if the author edited the review after
    /// the list was loaded, saving fails with a concurrency conflict.
    /// </summary>
    private async Task<Result> ChangeAsync(Guid reviewId, string concurrencyToken, Action<Review> change, CancellationToken cancellationToken)
    {
        var review = await reviews.GetByIdAsync(reviewId, cancellationToken);
        if (review is null)
            return Result.Failure(ReviewErrors.NotFound);

        if (!reviews.TrySetConcurrencyToken(review, concurrencyToken))
            return Result.Failure(CommonErrors.ConcurrencyConflict);

        var changed = DomainResult.Try(() => change(review));
        if (changed.IsFailure)
            return changed;

        return await unitOfWork.SaveChangesAsync(cancellationToken);
    }
}
