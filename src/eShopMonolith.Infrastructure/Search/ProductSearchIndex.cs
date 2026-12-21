using eShopMonolith.Application.Helpers;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Catalog;
using eShopMonolith.Application.Responses.Catalog;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Infrastructure.Context;
using Microsoft.EntityFrameworkCore;

namespace eShopMonolith.Infrastructure.Search;

internal sealed class ProductSearchIndex(AppDbContext db) : IProductSearchIndex
{
    /// <summary>
    /// Case- and accent-sensitive: the default collation would take "jacket" and "Jacket" for the same text and keep the
    /// old vector.
    /// </summary>
    private const string ExactCollation = "Latin1_General_100_BIN2";

    public async Task<IReadOnlyList<ProductSearchSource>> GetStaleAsync(int max, CancellationToken cancellationToken = default) =>
        await db.Set<Product>()
            .AsNoTracking()
            .Where(p => p.IsActive)
            .Select(ProductSearchText.Source)
            .Where(s => !db.Set<ProductSearchEmbedding>()
                .Any(e => e.ProductId == s.ProductId && EF.Functions.Collate(e.SourceText, ExactCollation) == s.Text))
            .OrderBy(s => s.ProductId) // creation order: the oldest waits least
            .Take(max)
            .ToListAsync(cancellationToken);

    public async Task StoreAsync(IReadOnlyList<ProductSearchVector> vectors, DateTime utcNow, CancellationToken cancellationToken = default)
    {
        var ids = vectors.Select(v => v.ProductId).ToList();
        var existing = await db.Set<ProductSearchEmbedding>()
            .Where(e => ids.Contains(e.ProductId))
            .ToDictionaryAsync(e => e.ProductId, cancellationToken);

        foreach (var vector in vectors)
        {
            if (existing.TryGetValue(vector.ProductId, out var embedding))
                embedding.Replace(vector.Text, vector.Vector, utcNow);
            else
                db.Add(ProductSearchEmbedding.Create(vector.ProductId, vector.Text, vector.Vector, utcNow));
        }
    }
}
