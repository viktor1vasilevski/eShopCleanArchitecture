using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Requests.Review;
using eShopMonolith.Application.Services;
using eShopMonolith.Application.Tests.Fakes;
using eShopMonolith.Application.Validations.Review;
using eShopMonolith.Application.Tests.Validations;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Enums;
using eShopMonolith.Domain.Exceptions;

namespace eShopMonolith.Application.Tests.Services;

public sealed class ReviewModerationServiceTests
{
    private const string Token = FakeReviewRepository.ValidToken;

    private readonly FakeReviewRepository _reviews = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly Product _lamp = Product.Create("Lamp", null, 10m, 5, Category.Create("Lamps", null));

    private ReviewModerationService CreateService(bool validate = true) =>
        new(_reviews, _unitOfWork, TestValidation.Use(new RejectReviewRequestValidator(), validate));

    private Review PendingReview(string userId = "user-ana")
    {
        var review = Review.Create(_lamp, Customer.Create(userId, "Ana"), 4, "Nice", "A good lamp.");
        _reviews.Items.Add(review);
        return review;
    }

    [Fact]
    public async Task Approving_makes_the_review_public()
    {
        var review = PendingReview();

        var result = await CreateService().ApproveAsync(review.Id, Token);

        Assert.True(result.IsSuccess);
        Assert.True(review.IsPublic);
        Assert.Equal(1, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Rejecting_hides_the_review_and_keeps_the_reason_for_the_author()
    {
        var review = PendingReview();

        var result = await CreateService().RejectAsync(review.Id, new RejectReviewRequest("Off topic.", Token));

        Assert.True(result.IsSuccess);
        Assert.Equal(ReviewStatus.Rejected, review.Status);
        Assert.Equal("Off topic.", review.RejectionReason);
        Assert.Equal(1, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task A_review_can_be_rejected_without_a_reason()
    {
        var review = PendingReview();

        var result = await CreateService().RejectAsync(review.Id, new RejectReviewRequest(null, Token));

        Assert.True(result.IsSuccess);
        Assert.Null(review.RejectionReason);
    }

    [Fact]
    public async Task A_reason_that_is_too_long_is_refused_and_nothing_is_saved()
    {
        var review = PendingReview();

        var result = await CreateService().RejectAsync(
            review.Id, new RejectReviewRequest(Text.OfLength(Review.RejectionReasonMaxLength + 1), Token));

        TestValidation.AssertInvalid(result, nameof(RejectReviewRequest.Reason));
        Assert.Equal(ReviewStatus.Pending, review.Status);
        Assert.Equal(0, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Behind_the_validator_the_review_itself_refuses_a_reason_that_is_too_long()
    {
        var review = PendingReview();

        var result = await CreateService(validate: false).RejectAsync(
            review.Id, new RejectReviewRequest(Text.OfLength(Review.RejectionReasonMaxLength + 1), Token));

        Assert.Equal(DomainErrorCodes.ReviewRejectionReasonTooLong, result.Error.Code);
        Assert.Equal(ReviewStatus.Pending, review.Status);
        Assert.Equal(0, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Approving_twice_is_refused()
    {
        var review = PendingReview();
        review.Approve();

        var result = await CreateService().ApproveAsync(review.Id, Token);

        Assert.Equal(DomainErrorCodes.ReviewAlreadyApproved, result.Error.Code);
        Assert.Equal(0, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task An_unreadable_token_is_a_conflict_and_changes_nothing()
    {
        var review = PendingReview();

        var approved = await CreateService().ApproveAsync(review.Id, ConcurrencyTokens.Invalid);
        var rejected = await CreateService().RejectAsync(review.Id, new RejectReviewRequest("Spam.", ConcurrencyTokens.Invalid));

        Assert.Equal(CommonErrors.ConcurrencyConflict, approved.Error);
        Assert.Equal(CommonErrors.ConcurrencyConflict, rejected.Error);
        Assert.Equal(ReviewStatus.Pending, review.Status);
        Assert.Equal(0, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task An_unknown_review_is_not_found()
    {
        var service = CreateService();

        Assert.Equal(ReviewErrors.NotFound, (await service.ApproveAsync(Guid.NewGuid(), Token)).Error);
        Assert.Equal(ReviewErrors.NotFound, (await service.RejectAsync(Guid.NewGuid(), new RejectReviewRequest(null, Token))).Error);
        Assert.Equal(ReviewErrors.NotFound, (await service.DeleteAsync(Guid.NewGuid())).Error);
        Assert.Equal(0, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Deleting_removes_the_review()
    {
        var review = PendingReview();

        var result = await CreateService().DeleteAsync(review.Id);

        Assert.True(result.IsSuccess);
        Assert.Empty(_reviews.Items);
        Assert.Equal(1, _unitOfWork.SaveCount);
    }

    [Fact]
    public async Task Only_pending_reviews_are_counted()
    {
        PendingReview("user-ana");
        PendingReview("user-bob");
        PendingReview("user-cleo").Approve();
        PendingReview("user-dan").Reject(null);

        Assert.Equal(2, await CreateService().CountPendingAsync());
    }
}
