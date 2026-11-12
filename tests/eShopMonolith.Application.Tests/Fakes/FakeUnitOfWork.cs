using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Tests.Fakes;

/// <summary>Counts saves and returns <see cref="NextResult"/> (success by default).</summary>
internal sealed class FakeUnitOfWork : IUnitOfWork
{
    public int SaveCount { get; private set; }

    public Result NextResult { get; set; } = Result.Success();

    public Task<Result> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        SaveCount++;
        return Task.FromResult(NextResult);
    }
}
