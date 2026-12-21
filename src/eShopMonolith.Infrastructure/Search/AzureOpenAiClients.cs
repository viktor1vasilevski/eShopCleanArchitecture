using System.ClientModel.Primitives;
using Azure.Core;
using eShopMonolith.Infrastructure.Options;
using Microsoft.Extensions.AI;
using OpenAI;
using OpenAI.Embeddings;

namespace eShopMonolith.Infrastructure.Search;

/// <summary>
/// The official OpenAI client against Azure OpenAI's v1 endpoint, signed in with an Entra token: the account has its
/// keys switched off.
/// </summary>
internal static class AzureOpenAiClients
{
    private const string Scope = "https://cognitiveservices.azure.com/.default";

    public static IEmbeddingGenerator<string, Embedding<float>> CreateEmbeddingGenerator(
        SemanticSearchOptions options, TokenCredential credential)
    {
        var endpoint = options.Endpoint ?? throw new InvalidOperationException("SemanticSearch:Endpoint is not set.");
        var clientOptions = new OpenAIClientOptions
        {
            Endpoint = new Uri(endpoint, "openai/v1/"),
            NetworkTimeout = TimeSpan.FromSeconds(30),
        };

        // The constructor that takes a token policy is marked "evaluation" (OPENAI001), but it is how Microsoft documents
        // keyless access to the v1 endpoint; the alternative, Azure.AI.OpenAI, exists only as a beta past 2.1.
#pragma warning disable OPENAI001
        var client = new EmbeddingClient(options.Deployment, new BearerTokenPolicy(credential, Scope), clientOptions);
#pragma warning restore OPENAI001

        return client.AsIEmbeddingGenerator(ProductSearchEmbedding.Dimensions);
    }
}
