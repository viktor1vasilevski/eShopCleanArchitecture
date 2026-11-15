using System.Data;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Tests.Fakes;

/// <summary>
/// Counts saves and returns <see cref="NextResult"/> (success by default). Transactions are recorded – with their
/// isolation and whether they were committed – so a test can check that a use case ran as one transaction; rolling back
/// the in-memory fakes is not simulated (the integration tests prove that with SQL Server).
/// </summary>
internal sealed class FakeUnitOfWork : IUnitOfWork
{
    public int SaveCount { get; private set; }

    public Result NextResult { get; set; } = Result.Success();

    public List<(IsolationLevel Isolation, bool Committed)> Transactions { get; } = [];

    public Task<Result> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        SaveCount++;
        return Task.FromResult(NextResult);
    }

    public async Task<Result> ExecuteInTransactionAsync(
        Func<CancellationToken, Task<Result>> work, IsolationLevel isolationLevel = IsolationLevel.ReadCommitted,
        CancellationToken cancellationToken = default)
    {
        var result = await work(cancellationToken);
        Transactions.Add((isolationLevel, result.IsSuccess));
        return result;
    }
}
