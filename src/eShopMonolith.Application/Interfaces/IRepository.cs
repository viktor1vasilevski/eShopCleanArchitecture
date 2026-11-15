using System.Linq.Expressions;
using eShopMonolith.Application.Requests.Shared;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Primitives;

namespace eShopMonolith.Application.Interfaces;

/// <summary>
/// Generic data access for one entity type (decision 1 in docs/OVERVIEW.md). Registered as an open generic,
/// so every entity gets one without extra code.
/// <list type="bullet">
/// <item>Writes: load the entity with <see cref="GetByIdAsync"/> (tracked), call its methods, then
/// <see cref="IUnitOfWork.SaveChangesAsync"/>.</item>
/// <item>Reads: project with a <c>selector</c> straight into a response. A projection can follow navigations
/// (<c>p =&gt; p.Category.Name</c>) without <c>Include</c>, and it is not tracked.</item>
/// </list>
/// When an entity must be loaded <b>with</b> its children (e.g. an order with its lines) or needs a special query,
/// add a specific repository (<c>IOrderRepository : IRepository&lt;Order&gt;</c>); the <c>Include</c> stays in Infrastructure.
/// </summary>
public interface IRepository<T> where T : Entity
{
    /// <summary>Loads the entity for a change (tracked), without its child collections. <c>null</c> if not found.</summary>
    Task<T?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Loads the first entity matching <paramref name="predicate"/> for a change (tracked), without its child collections.
    /// <c>null</c> if none. The predicate may follow navigations (<c>r =&gt; r.Customer.UserId == userId</c>).
    /// </summary>
    Task<T?> FindAsync(Expression<Func<T, bool>> predicate, CancellationToken cancellationToken = default);

    /// <summary>
    /// Projects the <b>one</b> row matching <paramref name="filter"/> (the first by <see cref="Entity.Id"/> if several
    /// match), or <c>default</c> if none – <c>null</c> for a reference type. Not tracked; the SQL reads one row
    /// (<c>TOP 1</c>). For "the item with this id" and "the customer's basket".
    /// </summary>
    Task<TResult?> FirstOrDefaultAsync<TResult>(
        Expression<Func<T, TResult>> selector,
        Expression<Func<T, bool>> filter,
        CancellationToken cancellationToken = default);

    /// <summary>Projects the matching rows (all rows when <paramref name="filter"/> is <c>null</c>). Not tracked.</summary>
    /// <param name="orderBy">Sort order; the default is by <see cref="Entity.Id"/>, i.e. creation order.</param>
    Task<IReadOnlyList<TResult>> GetAsync<TResult>(
        Expression<Func<T, TResult>> selector,
        Expression<Func<T, bool>>? filter = null,
        Func<IQueryable<T>, IOrderedQueryable<T>>? orderBy = null,
        CancellationToken cancellationToken = default);

    /// <summary>Counts the matching rows, then projects only the requested page. Not tracked.</summary>
    /// <param name="orderBy">Sort order; the default is by <see cref="Entity.Id"/>. Paging always needs a stable order.</param>
    Task<PagedResult<TResult>> GetPagedAsync<TResult>(
        PagedRequest request,
        Expression<Func<T, TResult>> selector,
        Expression<Func<T, bool>>? filter = null,
        Func<IQueryable<T>, IOrderedQueryable<T>>? orderBy = null,
        CancellationToken cancellationToken = default);

    Task<bool> ExistsAsync(Expression<Func<T, bool>> predicate, CancellationToken cancellationToken = default);

    /// <summary>Counts the matching rows (all rows when <paramref name="filter"/> is <c>null</c>).</summary>
    Task<int> CountAsync(Expression<Func<T, bool>>? filter = null, CancellationToken cancellationToken = default);

    /// <summary>Marks the entity for insert; it is written by <see cref="IUnitOfWork.SaveChangesAsync"/>.</summary>
    void Add(T entity);

    /// <summary>Marks the entity for delete; it is written by <see cref="IUnitOfWork.SaveChangesAsync"/>.</summary>
    void Remove(T entity);
}
