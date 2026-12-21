using eShopMonolith.Application.Diagnostics;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Catalog;
using Microsoft.Extensions.Logging;

namespace eShopMonolith.Application.Services;

/// <summary>
/// Runs in the background, never in the admin's request: saving a product must not wait for an outside model. A stale
/// vector is found by comparing texts, so no use case has to remember to mark a product (or a renamed category).
/// </summary>
internal sealed partial class ProductSearchIndexer(
    IProductSearchIndex index,
    ITextEmbedder embedder,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    ILogger<ProductSearchIndexer> logger) : IProductSearchIndexer
{
    public async Task<int> IndexStaleAsync(CancellationToken cancellationToken = default)
    {
        // Off: not even a look at the database.
        if (!embedder.IsEnabled)
            return 0;

        var stale = await index.GetStaleAsync(IProductSearchIndexer.BatchSize, cancellationToken);
        if (stale.Count == 0)
            return 0;

        using var span = ShopTelemetry.ActivitySource.StartActivity("Search.IndexProducts");
        span?.SetTag(ShopTelemetry.Tags.SearchBatchSize, stale.Count);

        var vectors = await embedder.EmbedAsync(stale.Select(s => s.Text).ToList(), cancellationToken);
        if (vectors.Count != stale.Count)
            throw new InvalidOperationException($"The model returned {vectors.Count} vectors for {stale.Count} texts.");

        await index.StoreAsync(
            stale.Zip(vectors, (source, vector) => new ProductSearchVector(source.ProductId, source.Text, vector)).ToList(),
            timeProvider.GetUtcNow().UtcDateTime,
            cancellationToken);

        // Another instance stored the same products first: theirs is as good, and anything still stale is found next time.
        var saved = await unitOfWork.SaveChangesAsync(cancellationToken);
        if (saved.IsFailure)
        {
            span.RecordFailure(saved.Error.Code);
            LogNotSaved(stale.Count, saved.Error.Code);
        }

        return stale.Count;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "{Count} product vectors were not saved ({Error}); the next round tries again.")]
    private partial void LogNotSaved(int count, string error);
}
