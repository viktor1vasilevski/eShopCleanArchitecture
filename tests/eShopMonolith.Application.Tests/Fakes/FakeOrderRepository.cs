using eShopMonolith.Application.Interfaces;
using eShopMonolith.Domain.Entities;

namespace eShopMonolith.Application.Tests.Fakes;

internal sealed class FakeOrderRepository : FakeRepository<Order>, IOrderRepository
{
    private int _next = 1000;

    public Task<Order?> GetWithLinesAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Items.FirstOrDefault(o => o.Id == id));

    public Task<Order?> GetWithLinesForCustomerAsync(Guid id, string userId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Items.FirstOrDefault(o => o.Id == id && o.Customer?.UserId == userId));

    public Task<IReadOnlyList<Order>> GetForCustomerAsync(string userId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Order>>([.. Items.Where(o => o.Customer?.UserId == userId)]);

    public Task<string> NextNumberAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult($"2026-{_next++:D6}");
}
