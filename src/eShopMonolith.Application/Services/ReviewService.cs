using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Helpers;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Review;
using eShopMonolith.Application.Responses.Review;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Application.Validations;
using eShopMonolith.Domain.Entities;
using FluentValidation;

namespace eShopMonolith.Application.Services;

internal sealed class ReviewService(
    IRepository<Review> reviews,
    IRepository<Product> products,
    IRepository<Customer> customers,
    IUnitOfWork unitOfWork,
    IValidator<ReviewRequest> validator) : IReviewService
{
    public Task<MyReviewResponse?> GetMyReviewAsync(string userId, Guid productId, CancellationToken cancellationToken = default) =>
        reviews.FirstOrDefaultAsync(
            ReviewProjections.Mine, filter: r => r.Customer.UserId == userId && r.ProductId == productId, cancellationToken);

    public async Task<Result<MyReviewResponse>> GetMyReviewByIdAsync(string userId, Guid reviewId, CancellationToken cancellationToken = default)
    {
        var review = await reviews.FirstOrDefaultAsync(
            ReviewProjections.Mine, filter: r => r.Customer.UserId == userId && r.Id == reviewId, cancellationToken);
        return review is null ? Result.Failure<MyReviewResponse>(ReviewErrors.NotFound) : Result.Success(review);
    }

    public Task<PagedResult<MyReviewResponse>> GetMyReviewsAsync(
        string userId, MyReviewListRequest request, CancellationToken cancellationToken = default) =>
        reviews.GetPagedAsync(
            request,
            ReviewProjections.Mine,
            filter: r => r.Customer.UserId == userId,
            orderBy: q => q.OrderByDescending(r => r.CreatedAtUtc).ThenBy(r => r.Id),
            cancellationToken);

    public async Task<Result<Guid>> CreateAsync(
        string userId, Guid productId, ReviewRequest request, CancellationToken cancellationToken = default)
    {
        if (await validator.CheckAsync(request, cancellationToken) is { } invalid)
            return Result.Failure<Guid>(invalid);

        // The admin has no Customer row, so this is also "only customers can review".
        var customer = await customers.FindAsync(c => c.UserId == userId, cancellationToken);
        if (customer is null)
            return Result.Failure<Guid>(ReviewErrors.NotACustomer);

        var product = await products.GetByIdAsync(productId, cancellationToken);
        if (product is null)
            return Result.Failure<Guid>(ReviewErrors.ProductNotAvailable);

        // Friendly check first; the unique index catches the race of two simultaneous posts.
        if (await reviews.ExistsAsync(r => r.CustomerId == customer.Id && r.ProductId == productId, cancellationToken))
            return Result.Failure<Guid>(ReviewErrors.AlreadyReviewed);

        var created = DomainResult.Try(() => Review.Create(product, customer, request.Rating, request.Title, request.Text));
        if (created.IsFailure)
            return Result.Failure<Guid>(created.Error);

        reviews.Add(created.Value);
        var saved = await unitOfWork.SaveChangesAsync(cancellationToken);
        if (saved.IsFailure)
            return Result.Failure<Guid>(saved.Error == CommonErrors.Duplicate ? ReviewErrors.AlreadyReviewed : saved.Error);

        return Result.Success(created.Value.Id);
    }

    public async Task<Result> UpdateAsync(string userId, Guid reviewId, ReviewRequest request, CancellationToken cancellationToken = default)
    {
        if (await validator.CheckAsync(request, cancellationToken) is { } invalid)
            return Result.Failure(invalid);

        var review = await GetOwnAsync(userId, reviewId, cancellationToken);
        if (review is null)
            return Result.Failure(ReviewErrors.NotFound);

        var edited = DomainResult.Try(() => review.Edit(request.Rating, request.Title, request.Text));
        if (edited.IsFailure)
            return edited;

        return await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task<Result> DeleteAsync(string userId, Guid reviewId, CancellationToken cancellationToken = default)
    {
        var review = await GetOwnAsync(userId, reviewId, cancellationToken);
        if (review is null)
            return Result.Failure(ReviewErrors.NotFound);

        reviews.Remove(review);
        return await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Someone else's review is reported as "not found", so ids of other reviews reveal nothing.</summary>
    private Task<Review?> GetOwnAsync(string userId, Guid reviewId, CancellationToken cancellationToken) =>
        reviews.FindAsync(r => r.Id == reviewId && r.Customer.UserId == userId, cancellationToken);
}
