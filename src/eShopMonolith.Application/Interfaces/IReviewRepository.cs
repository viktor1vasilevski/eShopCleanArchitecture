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
