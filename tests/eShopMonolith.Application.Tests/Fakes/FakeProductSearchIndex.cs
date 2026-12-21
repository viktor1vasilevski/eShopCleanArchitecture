using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Catalog;
using eShopMonolith.Application.Responses.Catalog;

namespace eShopMonolith.Application.Tests.Fakes;

/// <summary>Hands out <see cref="Stale"/> and keeps what was stored; the SQL comparison of texts is an integration test.</summary>
internal sealed class FakeProductSearchIndex : IProductSearchIndex
{
    public List<ProductSearchSource> Stale { get; } = [];

    public int StaleQueries { get; private set; }

    public int? LastMax { get; private set; }

    public List<ProductSearchVector> Stored { get; } = [];

    public DateTime? StoredAtUtc { get; private set; }

    public Task<IReadOnlyList<ProductSearchSource>> GetStaleAsync(int max, CancellationToken cancellationToken = default)
    {
        StaleQueries++;
        LastMax = max;
        return Task.FromResult<IReadOnlyList<ProductSearchSource>>(Stale.Take(max).ToList());
    }

    public Task StoreAsync(IReadOnlyList<ProductSearchVector> vectors, DateTime utcNow, CancellationToken cancellationToken = default)
    {
        Stored.AddRange(vectors);
        StoredAtUtc = utcNow;
        return Task.CompletedTask;
    }
}
