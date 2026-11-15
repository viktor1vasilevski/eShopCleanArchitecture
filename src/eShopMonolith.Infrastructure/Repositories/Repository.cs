using System.Linq.Expressions;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Shared;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Primitives;
using eShopMonolith.Infrastructure.Context;
using Microsoft.EntityFrameworkCore;

namespace eShopMonolith.Infrastructure.Repositories;

/// <summary>
/// EF Core implementation of <see cref="IRepository{T}"/>, registered as an open generic.
/// A specific repository derives from it and adds the queries that need <c>Include</c>.
/// </summary>
internal class Repository<T>(AppDbContext db) : IRepository<T> where T : Entity
{
    protected AppDbContext Db { get; } = db;

    protected DbSet<T> Set => Db.Set<T>();

    public virtual Task<T?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        Set.FirstOrDefaultAsync(e => e.Id == id, cancellationToken);

    public Task<T?> FindAsync(Expression<Func<T, bool>> predicate, CancellationToken cancellationToken = default) =>
        Set.FirstOrDefaultAsync(predicate, cancellationToken);

    public Task<TResult?> FirstOrDefaultAsync<TResult>(
        Expression<Func<T, TResult>> selector,
        Expression<Func<T, bool>> filter,
        CancellationToken cancellationToken = default) =>
        Query(filter, orderBy: null).Select(selector).FirstOrDefaultAsync(cancellationToken)!;

    public async Task<IReadOnlyList<TResult>> GetAsync<TResult>(
        Expression<Func<T, TResult>> selector,
        Expression<Func<T, bool>>? filter = null,
        Func<IQueryable<T>, IOrderedQueryable<T>>? orderBy = null,
        CancellationToken cancellationToken = default) =>
        await Query(filter, orderBy).Select(selector).ToListAsync(cancellationToken);

    public async Task<PagedResult<TResult>> GetPagedAsync<TResult>(
        PagedRequest request,
        Expression<Func<T, TResult>> selector,
        Expression<Func<T, bool>>? filter = null,
        Func<IQueryable<T>, IOrderedQueryable<T>>? orderBy = null,
        CancellationToken cancellationToken = default)
    {
        var query = Query(filter, orderBy);

        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query
            .Skip(request.Skip)
            .Take(request.PageSize)
            .Select(selector)
            .ToListAsync(cancellationToken);

        return new PagedResult<TResult>(items, request.Page, request.PageSize, totalCount);
    }

    public Task<bool> ExistsAsync(Expression<Func<T, bool>> predicate, CancellationToken cancellationToken = default) =>
        Set.AnyAsync(predicate, cancellationToken);

    public Task<int> CountAsync(Expression<Func<T, bool>>? filter = null, CancellationToken cancellationToken = default) =>
        filter is null ? Set.CountAsync(cancellationToken) : Set.CountAsync(filter, cancellationToken);

    public void Add(T entity) => Set.Add(entity);

    public void Remove(T entity) => Set.Remove(entity);

    /// <summary>
    /// Optimistic concurrency for entities with a shadow <c>rowversion</c> (<paramref name="rowVersionProperty"/>): sets
    /// its original value to the base64 token the user loaded, so EF Core adds "WHERE RowVersion = token" to the UPDATE
    /// and the save fails if the row changed after the form was opened. A token that cannot be read cannot match the
    /// stored version either: <c>false</c>.
    /// </summary>
    protected bool TrySetRowVersion(T entity, string rowVersionProperty, string concurrencyToken)
    {
        byte[] rowVersion;
        try
        {
            rowVersion = Convert.FromBase64String(concurrencyToken);
        }
        catch (FormatException)
        {
            return false;
        }

        Db.Entry(entity).Property<byte[]>(rowVersionProperty).OriginalValue = rowVersion;
        return true;
    }

    /// <summary>Reads are not tracked; ordered by id (creation order) unless the caller says otherwise.</summary>
    private IQueryable<T> Query(Expression<Func<T, bool>>? filter, Func<IQueryable<T>, IOrderedQueryable<T>>? orderBy)
    {
        IQueryable<T> query = Set.AsNoTracking();
        if (filter is not null)
            query = query.Where(filter);

        return orderBy is not null ? orderBy(query) : query.OrderBy(e => e.Id);
    }
}
