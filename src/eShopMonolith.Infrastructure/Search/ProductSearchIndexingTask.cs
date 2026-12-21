using eShopMonolith.Application.Interfaces;
using eShopMonolith.Infrastructure.Background;
using Microsoft.Extensions.DependencyInjection;

namespace eShopMonolith.Infrastructure.Search;

/// <summary>
/// Every sweep, so only while the database is awake anyway (an admin who saves a product keeps it awake): a changed
/// product is found by meaning within one sweep interval, and the first run fills in the whole catalog.
/// </summary>
internal sealed class ProductSearchIndexingTask(IServiceScopeFactory scopeFactory, ITextEmbedder embedder) : ISweepTask
{
    /// <summary>A thousand products per sweep; the rest waits for the next one.</summary>
    private const int MaxBatchesPerSweep = 20;

    public string Name => "product search index";

    public async Task RunIfDueAsync(DateTime utcNow, CancellationToken cancellationToken)
    {
        if (!embedder.IsEnabled)
            return;

        for (var batch = 0; batch < MaxBatchesPerSweep; batch++)
        {
            // A scope per batch: each save starts from a fresh context.
            await using var scope = scopeFactory.CreateAsyncScope();
            var found = await scope.ServiceProvider.GetRequiredService<IProductSearchIndexer>().IndexStaleAsync(cancellationToken);
            if (found < IProductSearchIndexer.BatchSize)
                return;
        }
    }
}
