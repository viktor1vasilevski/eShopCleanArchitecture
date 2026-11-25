using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Review;
using eShopMonolith.Application.Responses.Review;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Entities;

namespace eShopMonolith.Application.Tests.Fakes;

/// <summary>
/// The row version is a shadow property of EF Core, so here only the token's format is checked (as in
/// <see cref="FakeProductRepository"/>); the real conflict is covered by the integration tests.
/// </summary>
internal sealed class FakeReviewRepository : FakeRepository<Review>, IReviewRepository
{
    public const string ValidToken = FakeProductRepository.ValidToken;

    public Task<PagedResult<ReviewModerationItemResponse>> GetModerationPagedAsync(
        ReviewModerationListRequest request, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Covered by the integration tests.");

    public bool TrySetConcurrencyToken(Review review, string concurrencyToken) => ConcurrencyTokens.IsValid(concurrencyToken);
}
