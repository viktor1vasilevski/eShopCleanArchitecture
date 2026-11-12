using System.Linq.Expressions;
using eShopMonolith.Application.Responses.Review;
using eShopMonolith.Domain.Entities;

namespace eShopMonolith.Application.Services;

/// <summary>Review projections shared by the customer's own pages and the admin's customer details.</summary>
internal static class ReviewProjections
{
    public static readonly Expression<Func<Review, MyReviewResponse>> Mine = r => new MyReviewResponse(
        r.Id, r.ProductId, r.Product.Name.Value, r.Rating.Value, r.Title, r.Text, r.Status, r.RejectionReason,
        r.CreatedAtUtc, r.UpdatedAtUtc);
}
