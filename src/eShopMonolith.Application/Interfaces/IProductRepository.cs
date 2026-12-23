using System.Linq.Expressions;
using eShopMonolith.Application.Requests.Catalog;
using eShopMonolith.Application.Responses.Product;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Entities;

namespace eShopMonolith.Application.Interfaces;

/// <summary>Adds the row version, a shadow property the domain does not know.</summary>
public interface IProductRepository : IRepository<Product>
{
    /// <summary>Including the concurrency token.</summary>
    Task<ProductResponse?> GetForEditAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// The version the user was editing: saving fails if someone else saved meanwhile. <c>false</c> for an unreadable
    /// token.
    /// </summary>
    bool TrySetConcurrencyToken(Product product, string concurrencyToken);

    /// <summary>The version of a loaded or just saved product, as in <see cref="ProductResponse.ConcurrencyToken"/>.</summary>
    string GetConcurrencyToken(Product product);

    /// <summary>
    /// Locks the product until the transaction ends, then loads it: another stock change waits (ADR 0013). Throws outside
    /// a transaction.
    /// </summary>
    Task<Product?> GetForStockChangeAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// The shop's search with a meaning: active products whose name contains <see cref="Requests.Shared.PagedRequest.Search"/>
    /// or whose vector is close enough to <paramref name="queryVector"/> (the limit is a setting). Name matches first,
    /// then the closest. Not tracked.
    /// </summary>
    Task<PagedResult<TResult>> SearchCatalogAsync<TResult>(
        CatalogProductListRequest request,
        float[] queryVector,
        Expression<Func<Product, TResult>> selector,
        CancellationToken cancellationToken = default);
}
