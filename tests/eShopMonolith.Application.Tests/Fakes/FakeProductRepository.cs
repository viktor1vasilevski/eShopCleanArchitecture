using System.Linq.Expressions;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Catalog;
using eShopMonolith.Application.Responses.Product;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Entities;

namespace eShopMonolith.Application.Tests.Fakes;

internal sealed class FakeProductRepository : FakeRepository<Product>, IProductRepository
{
    public const string ValidToken = "AAAAAAAAB9E="; // any base64 value

    /// <summary>The vector of the last search by meaning; <c>null</c> if the service searched by name only.</summary>
    public float[]? LastQueryVector { get; private set; }

    public Task<ProductResponse?> GetForEditAsync(Guid id, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Covered by the integration tests.");

    public bool TrySetConcurrencyToken(Product product, string concurrencyToken) => ConcurrencyTokens.IsValid(concurrencyToken);

    public string GetConcurrencyToken(Product product) => ValidToken;

    // No lock in memory; but like the real one it refuses to run outside a transaction.
    public Task<Product?> GetForStockChangeAsync(Guid id, CancellationToken cancellationToken = default)
    {
        FakeUnitOfWork.RequireTransaction();
        return Task.FromResult(Items.FirstOrDefault(p => p.Id == id));
    }

    /// <summary>
    /// Records the vector and returns every active product: distances and ranking need SQL Server and are covered by the
    /// integration tests.
    /// </summary>
    public Task<PagedResult<TResult>> SearchCatalogAsync<TResult>(
        CatalogProductListRequest request,
        float[] queryVector,
        Expression<Func<Product, TResult>> selector,
        CancellationToken cancellationToken = default)
    {
        LastQueryVector = queryVector;
        var items = Items.Where(p => p.IsActive).AsQueryable().Select(selector).ToList();
        return Task.FromResult(new PagedResult<TResult>(items, request.Page, request.PageSize, items.Count));
    }
}
