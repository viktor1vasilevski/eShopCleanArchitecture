using System.Data;
using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Interfaces;

/// <summary>One database context, so one unit of work for the whole app.</summary>
public interface IUnitOfWork
{
    /// <summary>
    /// Expected database errors (duplicate value, row still referenced, concurrent edit) come back as a failed
    /// <see cref="Result"/>; anything else is an exception.
    /// </summary>
    Task<Result> SaveChangesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// For a use case that saves more than once (Identity saves on its own). Committed only on success; a failure rolls
    /// everything back. After a transient error <paramref name="work"/> runs again on a cleared change tracker, so it
    /// must load everything it changes itself.
    /// </summary>
    Task<Result> ExecuteInTransactionAsync(
        Func<CancellationToken, Task<Result>> work,
        IsolationLevel isolationLevel = IsolationLevel.ReadCommitted,
        CancellationToken cancellationToken = default);
}
