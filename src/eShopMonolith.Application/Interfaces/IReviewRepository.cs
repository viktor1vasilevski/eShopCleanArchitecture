using eShopMonolith.Application.Requests.Review;
using eShopMonolith.Application.Responses.Review;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Entities;

namespace eShopMonolith.Application.Interfaces;

/// <summary>Adds the row version, so the admin approves exactly what they read.</summary>
public interface IReviewRepository : IRepository<Review>
{
    /// <summary>Oldest first, with a concurrency token per review.</summary>
    Task<PagedResult<ReviewModerationItemResponse>> GetModerationPagedAsync(
        ReviewModerationListRequest request, CancellationToken cancellationToken = default);

    /// <summary><c>false</c> for an unreadable token.</summary>
    bool TrySetConcurrencyToken(Review review, string concurrencyToken);
}
