using eShopMonolith.Application.Interfaces;
using eShopMonolith.Domain.Entities;

namespace eShopMonolith.Application.Tests.Fakes;

/// <summary>In memory the navigations are already set by the domain, so "Include" is a no-op here.</summary>
internal sealed class FakeBasketRepository : FakeRepository<Basket>, IBasketRepository
{
    public Task<Basket?> GetForCustomerAsync(string userId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Items.FirstOrDefault(b => b.Customer.UserId == userId));
}
