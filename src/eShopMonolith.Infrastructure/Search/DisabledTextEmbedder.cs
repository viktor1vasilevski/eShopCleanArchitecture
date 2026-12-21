using eShopMonolith.Application.Interfaces;

namespace eShopMonolith.Infrastructure.Search;

/// <summary>No model configured: the search is by name only and nothing is embedded.</summary>
internal sealed class DisabledTextEmbedder : ITextEmbedder
{
    public bool IsEnabled => false;

    public Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> texts, CancellationToken cancellationToken = default) =>
        throw new InvalidOperationException("Search by meaning is not configured (SemanticSearch:Endpoint).");
}
