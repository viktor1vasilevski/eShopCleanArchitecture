using System.Linq.Expressions;
using eShopMonolith.Application.Requests.Shared;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Primitives;

namespace eShopMonolith.Application.Interfaces;

/// <summary>
/// Writes: load tracked (<see cref="GetByIdAsync"/>), call the entity's methods, save. Reads: project straight into a
/// response (navigations work without <c>Include</c>). Children that must be loaded with the entity need a specific
/// repository (ADR 0003).
/// </summary>
public interface IRepository<T> where T : Entity
{
    /// <summary>Tracked, without its child collections.</summary>
    Task<T?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Tracked, without its child collections. The predicate may follow navigations.</summary>
    Task<T?> FindAsync(Expression<Func<T, bool>> predicate, CancellationToken cancellationToken = default);

    /// <summary>Not tracked; the first by <see cref="Entity.Id"/> if several match (<c>TOP 1</c>).</summary>
    Task<TResult?> FirstOrDefaultAsync<TResult>(
        Expression<Func<T, TResult>> selector,
        Expression<Func<T, bool>> filter,
        CancellationToken cancellationToken = default);

    /// <summary>Not tracked. No filter = all rows.</summary>
    /// <param name="orderBy">Default: by <see cref="Entity.Id"/>, i.e. creation order.</param>
    Task<IReadOnlyList<TResult>> GetAsync<TResult>(
        Expression<Func<T, TResult>> selector,
        Expression<Func<T, bool>>? filter = null,
        Func<IQueryable<T>, IOrderedQueryable<T>>? orderBy = null,
        CancellationToken cancellationToken = default);

    /// <summary>Not tracked.</summary>
    /// <param name="orderBy">Default: by <see cref="Entity.Id"/>. Paging always needs a stable order.</param>
    Task<PagedResult<TResult>> GetPagedAsync<TResult>(
        PagedRequest request,
        Expression<Func<T, TResult>> selector,
        Expression<Func<T, bool>>? filter = null,
        Func<IQueryable<T>, IOrderedQueryable<T>>? orderBy = null,
        CancellationToken cancellationToken = default);

    Task<bool> ExistsAsync(Expression<Func<T, bool>> predicate, CancellationToken cancellationToken = default);

    Task<int> CountAsync(Expression<Func<T, bool>>? filter = null, CancellationToken cancellationToken = default);

    /// <summary>One <c>GROUP BY</c>: the number of rows per key. A key no row has is missing, not 0.</summary>
    Task<IReadOnlyDictionary<TKey, int>> CountByAsync<TKey>(
        Expression<Func<T, TKey>> key,
        Expression<Func<T, bool>>? filter = null,
        CancellationToken cancellationToken = default)
        where TKey : notnull;

    void Add(T entity);

    void Remove(T entity);
}
