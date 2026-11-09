using System.Linq.Expressions;
using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Helpers;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Review;
using eShopMonolith.Application.Responses.Review;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Entities;

namespace eShopMonolith.Application.Services;

/// <summary>
/// A customer's own reviews. The product name in the responses comes through <c>Review.Product</c> (a JOIN);
/// eShopAzure asked the Catalog module for the names and merged them in memory.
/// </summary>
internal sealed class ReviewService(
    IRepository<Review> reviews,
    IRepository<Product> products,
    IRepository<Customer> customers,
    IUnitOfWork unitOfWork) : IReviewService
{
    private static readonly Expression<Func<Review, MyReviewResponse>> ToMyReview = r => new MyReviewResponse(
        r.Id, r.ProductId, r.Product.Name.Value, r.Rating.Value, r.Title, r.Text, r.Status, r.RejectionReason,
        r.CreatedAtUtc, r.UpdatedAtUtc);

    public async Task<MyReviewResponse?> GetMyReviewAsync(string userId, Guid productId, CancellationToken cancellationToken = default)
    {
        var found = await reviews.GetAsync(
            ToMyReview, filter: r => r.Customer.UserId == userId && r.ProductId == productId, cancellationToken: cancellationToken);
        return found.Count == 0 ? null : found[0];
    }

    public async Task<Result<MyReviewResponse>> GetMyReviewByIdAsync(string userId, Guid reviewId, CancellationToken cancellationToken = default)
    {
        var found = await reviews.GetAsync(
            ToMyReview, filter: r => r.Customer.UserId == userId && r.Id == reviewId, cancellationToken: cancellationToken);
        return found.Count == 0 ? Result.Failure<MyReviewResponse>(ReviewErrors.NotFound) : Result.Success(found[0]);
    }

    public Task<PagedResult<MyReviewResponse>> GetMyReviewsAsync(
        string userId, MyReviewListRequest request, CancellationToken cancellationToken = default) =>
        reviews.GetPagedAsync(
            request,
            ToMyReview,
            filter: r => r.Customer.UserId == userId,
            orderBy: q => q.OrderByDescending(r => r.CreatedAtUtc).ThenBy(r => r.Id),
            cancellationToken);

    public async Task<Result<Guid>> CreateAsync(
        string userId, Guid productId, ReviewRequest request, CancellationToken cancellationToken = default)
    {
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

        // The domain refuses a hidden product.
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
