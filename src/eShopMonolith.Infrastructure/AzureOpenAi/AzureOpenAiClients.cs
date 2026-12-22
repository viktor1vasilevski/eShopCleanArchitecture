using System.ClientModel.Primitives;
using Azure.Core;
using eShopMonolith.Infrastructure.Options;
using eShopMonolith.Infrastructure.Search;
using Microsoft.Extensions.AI;
using OpenAI;
using OpenAI.Chat;
using OpenAI.Embeddings;

namespace eShopMonolith.Infrastructure.AzureOpenAi;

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

    /// <summary>Three rounds of tool calls, then the answer.</summary>
    public const int MaxModelCalls = 4;

    /// <summary>
    /// Chat Completions in the loop that runs the tools the model asks for, at most <see cref="MaxModelCalls"/> calls
    /// per message. A reasoning model accepts tools here only without reasoning; the Responses API allows both, but is
    /// "evaluation" as a whole (OPENAI001), and the quality check found no better answers with it.
    /// </summary>
    public static IChatClient CreateAssistantChatClient(Uri endpoint, string deployment, TokenCredential credential)
    {
        var clientOptions = new OpenAIClientOptions
        {
            Endpoint = new Uri(endpoint, "openai/v1/"),
            NetworkTimeout = TimeSpan.FromSeconds(30),
        };

#pragma warning disable OPENAI001 // the token-policy constructor, as above
        var client = new ChatClient(deployment, new BearerTokenPolicy(credential, Scope), clientOptions);
#pragma warning restore OPENAI001

        return WithToolLoop(client.AsIChatClient());
    }

    /// <summary>Runs the tools the model asks for and calls it again with their results.</summary>
    internal static IChatClient WithToolLoop(IChatClient client) =>
        client
            .AsBuilder()
            // The loop counts the rounds of tool calls; the call that must answer without tools comes on top.
            .UseFunctionInvocation(configure: loop => loop.MaximumIterationsPerRequest = MaxModelCalls - 1)
            .Build();
}
