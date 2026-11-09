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
}
