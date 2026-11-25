using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Responses.Discount;
using eShopMonolith.Domain.Entities;

namespace eShopMonolith.Application.Tests.Fakes;

/// <summary>
/// The row version is a shadow property of EF Core, so here only the token's format is checked (as in
/// <see cref="FakeProductRepository"/>); the real conflict is covered by the integration tests.
/// </summary>
internal sealed class FakeDiscountRepository : FakeRepository<Discount>, IDiscountRepository
{
    public const string ValidToken = FakeProductRepository.ValidToken;

    public Task<DiscountResponse?> GetForEditAsync(Guid id, DateTime utcNow, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Covered by the integration tests.");

    public bool TrySetConcurrencyToken(Discount discount, string concurrencyToken) => ConcurrencyTokens.IsValid(concurrencyToken);
}
