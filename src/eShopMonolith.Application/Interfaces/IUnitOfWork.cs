using System.Data;
using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Interfaces;

/// <summary>
/// Saves everything a use case changed in <b>one</b> transaction. There is one database context,
/// so there is one unit of work for the whole app (the plain-monolith difference to eShopAzure).
/// </summary>
public interface IUnitOfWork
{
    /// <summary>
    /// Writes all pending changes. Database errors we expect (duplicate value, row still referenced,
    /// concurrent edit) come back as a failed <see cref="Result"/>; anything else is an exception.
    /// </summary>
    Task<Result> SaveChangesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Runs <paramref name="work"/> as <b>one</b> transaction – for a use case that saves more than once, e.g. because
    /// Identity saves on its own (Phase 21). Committed only if <paramref name="work"/> returns a success; a failure or
    /// an exception rolls everything back, and after a failure nothing of it stays pending for a later save.
    /// <para>
    /// The application says <b>that</b> it is one transaction and how isolated; Infrastructure knows <b>how</b> (the
    /// retrying execution strategy runs <paramref name="work"/> again from the start after a transient error, on a cleared
    /// change tracker – so it must load everything it changes itself, not use entities loaded before the call).
    /// </para>
    /// </summary>
    Task<Result> ExecuteInTransactionAsync(
        Func<CancellationToken, Task<Result>> work,
        IsolationLevel isolationLevel = IsolationLevel.ReadCommitted,
        CancellationToken cancellationToken = default);
}
