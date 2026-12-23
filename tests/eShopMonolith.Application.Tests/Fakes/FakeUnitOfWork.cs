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
    // Flows with the async calls of the work only, so tests running in parallel do not see each other's transactions.
    private static readonly AsyncLocal<bool> s_inTransaction = new();

    /// <summary>
    /// Whether the calling code runs inside <see cref="ExecuteInTransactionAsync"/>. The fakes of the locking loads
    /// (<see cref="IBasketRepository.GetForCheckoutAsync"/>, …) throw without one, like the real repositories.
    /// </summary>
    public static bool InTransaction => s_inTransaction.Value;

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
        Func<CancellationToken, Task<bool>>? isCommitted = null,
        CancellationToken cancellationToken = default)
    {
        // Set inside this async method: the change flows into the work and is undone for the caller when it returns.
        s_inTransaction.Value = true;
        var result = await work(cancellationToken);
        Transactions.Add((isolationLevel, result.IsSuccess));
        return result;
    }

    /// <summary>What the real repositories do when a row lock is asked for outside a transaction.</summary>
    public static void RequireTransaction()
    {
        if (!InTransaction)
            throw new InvalidOperationException("A row lock lasts only until its transaction ends.");
    }
}
