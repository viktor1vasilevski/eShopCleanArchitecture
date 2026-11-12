using eShopMonolith.Application.Requests.Review;
using eShopMonolith.Application.Responses.Review;
using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Interfaces;

/// <summary>Public, read-only: only approved reviews. The rating summary is part of the catalog responses.</summary>
public interface IReviewQueryService
{
    Task<PagedResult<ReviewResponse>> GetApprovedAsync(ProductReviewListRequest request, CancellationToken cancellationToken = default);
}
