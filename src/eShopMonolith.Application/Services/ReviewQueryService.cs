using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Review;
using eShopMonolith.Application.Responses.Review;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Enums;

namespace eShopMonolith.Application.Services;

internal sealed class ReviewQueryService(IRepository<Review> reviews) : IReviewQueryService
{
    /// <summary>The author's current display name comes through <c>Review.Customer</c>.</summary>
    public Task<PagedResult<ReviewResponse>> GetApprovedAsync(ProductReviewListRequest request, CancellationToken cancellationToken = default)
    {
        var productId = request.ProductId;
        return reviews.GetPagedAsync(
            request,
            r => new ReviewResponse(
                r.Id, r.Customer.DisplayName.Value, r.Rating.Value, r.Title, r.Text, r.CreatedAtUtc, r.UpdatedAtUtc),
            filter: r => r.ProductId == productId && r.Status == ReviewStatus.Approved,
            orderBy: q => q.OrderByDescending(r => r.CreatedAtUtc).ThenBy(r => r.Id),
            cancellationToken);
    }
}
