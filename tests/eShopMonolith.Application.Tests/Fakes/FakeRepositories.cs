using System.Linq.Expressions;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Shared;
using eShopMonolith.Application.Responses.Product;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Primitives;

namespace eShopMonolith.Application.Tests.Fakes;

/// <summary>
/// In-memory <see cref="IRepository{T}"/>: the same expressions the services pass to EF Core are compiled and run on a list.
/// Enough to test the services' decisions; how EF Core translates them is covered by the integration tests.
/// </summary>
internal class FakeRepository<T> : IRepository<T> where T : Entity
{
    public List<T> Items { get; } = [];

    public Task<T?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Items.SingleOrDefault(e => e.Id == id));

    public Task<T?> FindAsync(Expression<Func<T, bool>> predicate, CancellationToken cancellationToken = default) =>
        Task.FromResult(Items.AsQueryable().FirstOrDefault(predicate));

    public Task<IReadOnlyList<TResult>> GetAsync<TResult>(
        Expression<Func<T, TResult>> selector,
        Expression<Func<T, bool>>? filter = null,
        Func<IQueryable<T>, IOrderedQueryable<T>>? orderBy = null,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<TResult>>(Query(filter, orderBy).Select(selector).ToList());

    public Task<PagedResult<TResult>> GetPagedAsync<TResult>(
        PagedRequest request,
        Expression<Func<T, TResult>> selector,
        Expression<Func<T, bool>>? filter = null,
        Func<IQueryable<T>, IOrderedQueryable<T>>? orderBy = null,
        CancellationToken cancellationToken = default)
    {
        var query = Query(filter, orderBy);
        var items = query.Skip(request.Skip).Take(request.PageSize).Select(selector).ToList();
        return Task.FromResult(new PagedResult<TResult>(items, request.Page, request.PageSize, query.Count()));
    }

    public Task<bool> ExistsAsync(Expression<Func<T, bool>> predicate, CancellationToken cancellationToken = default) =>
        Task.FromResult(Items.AsQueryable().Any(predicate));

    public Task<int> CountAsync(Expression<Func<T, bool>>? filter = null, CancellationToken cancellationToken = default) =>
        Task.FromResult(filter is null ? Items.Count : Items.AsQueryable().Count(filter));

    public void Add(T entity) => Items.Add(entity);

    public void Remove(T entity) => Items.Remove(entity);

    private IQueryable<T> Query(Expression<Func<T, bool>>? filter, Func<IQueryable<T>, IOrderedQueryable<T>>? orderBy)
    {
        var query = Items.AsQueryable();
        if (filter is not null)
            query = query.Where(filter);
        return orderBy is not null ? orderBy(query) : query.OrderBy(e => e.Id);
    }
}

internal sealed class FakeProductRepository : FakeRepository<Product>, IProductRepository
{
    public const string ValidToken = "AAAAAAAAB9E="; // any base64 value

    public Task<ProductResponse?> GetForEditAsync(Guid id, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Covered by the integration tests.");

    public bool TrySetConcurrencyToken(Product product, string concurrencyToken)
    {
        try
        {
            Convert.FromBase64String(concurrencyToken);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}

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
