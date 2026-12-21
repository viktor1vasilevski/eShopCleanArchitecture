namespace eShopMonolith.Application.Interfaces;

/// <summary>Keeps the product vectors in step with the catalog, in the background (search by meaning).</summary>
public interface IProductSearchIndexer
{
    /// <summary>Products embedded in one call to the model.</summary>
    const int BatchSize = 50;

    /// <summary>
    /// Embeds one batch of stale products in one call to the model and saves it. Returns how many were stale: 0 means
    /// the index is up to date (or search by meaning is off).
    /// </summary>
    Task<int> IndexStaleAsync(CancellationToken cancellationToken = default);
}
