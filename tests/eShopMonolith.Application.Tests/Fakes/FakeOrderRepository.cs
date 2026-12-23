using eShopMonolith.Application.Interfaces;
using eShopMonolith.Domain.Entities;

namespace eShopMonolith.Application.Tests.Fakes;

internal sealed class FakeOrderRepository : FakeRepository<Order>, IOrderRepository
{
    private int _next = 1000;

    // No locks in memory; but like the real ones the loads for a cancel refuse to run outside a transaction.
    public Task<Order?> GetForCancelAsync(Guid id, CancellationToken cancellationToken = default)
    {
        FakeUnitOfWork.RequireTransaction();
        return Task.FromResult(Items.FirstOrDefault(o => o.Id == id));
    }

    public Task<Order?> GetForCancelByCustomerAsync(Guid id, string userId, CancellationToken cancellationToken = default)
    {
        FakeUnitOfWork.RequireTransaction();
        return Task.FromResult(Items.FirstOrDefault(o => o.Id == id && o.Customer?.UserId == userId));
    }

    public Task<Order?> GetWithPaymentAsync(Guid id, CancellationToken cancellationToken = default) => GetByIdAsync(id, cancellationToken);

    public Task<IReadOnlyList<Order>> GetForCustomerAsync(string userId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Order>>([.. Items.Where(o => o.Customer?.UserId == userId)]);

    public Task<string> NextNumberAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult($"2026-{_next++:D6}");
}
