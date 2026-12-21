using eShopMonolith.Application.Interfaces;
using Microsoft.Extensions.AI;

namespace eShopMonolith.Infrastructure.Search;

/// <summary>
/// Through <see cref="IEmbeddingGenerator{TInput, TEmbedding}"/>, so another provider is a registration, not a rewrite.
/// The client behind it is made in <c>InfrastructureServiceCollectionExtensions</c> (Azure OpenAI, managed identity).
/// </summary>
internal sealed class AzureOpenAiTextEmbedder(IEmbeddingGenerator<string, Embedding<float>> generator) : ITextEmbedder
{
    private static readonly EmbeddingGenerationOptions Options = new() { Dimensions = ProductSearchEmbedding.Dimensions };

    public bool IsEnabled => true;

    public async Task<IReadOnlyList<float[]>> EmbedAsync(IReadOnlyList<string> texts, CancellationToken cancellationToken = default)
    {
        var embeddings = await generator.GenerateAsync(texts, Options, cancellationToken);
        return embeddings.Select(e => e.Vector.ToArray()).ToList();
    }
}
