using eShopMonolith.Application.Requests.Catalog;
using eShopMonolith.Application.Responses.Catalog;

namespace eShopMonolith.Application.Interfaces;

/// <summary>The stored vector of each product, for search by meaning. Changes are saved through <see cref="IUnitOfWork"/>.</summary>
public interface IProductSearchIndex
{
    /// <summary>
    /// Active products without a vector, or whose <see cref="Helpers.ProductSearchText"/> is no longer the text their
    /// vector was made from (the product, or its category, changed).
    /// </summary>
    Task<IReadOnlyList<ProductSearchSource>> GetStaleAsync(int max, CancellationToken cancellationToken = default);

    /// <summary>Adds or replaces the vectors; written by the next save.</summary>
    Task StoreAsync(IReadOnlyList<ProductSearchVector> vectors, DateTime utcNow, CancellationToken cancellationToken = default);
}
