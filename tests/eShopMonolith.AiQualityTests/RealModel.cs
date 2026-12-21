using System.Globalization;
using Azure.Identity;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Infrastructure.Assistant;
using eShopMonolith.Infrastructure.AzureOpenAi;
using eShopMonolith.Infrastructure.Options;
using eShopMonolith.Infrastructure.Search;

namespace eShopMonolith.AiQualityTests;

/// <summary>
/// The models the app would use, from the same settings as environment variables (<c>SemanticSearch__Endpoint</c>,
/// optionally <c>SemanticSearch__Deployment</c>, <c>SemanticSearch__MaxDistance</c> and <c>ShoppingAssistant__Deployment</c>).
/// Signs in with your <c>az login</c>.
/// </summary>
internal static class RealModel
{
    private static readonly AzureCliCredential Credential = new();

    public static SemanticSearchOptions Options { get; } = Read();

    public static bool IsConfigured => Options.IsConfigured;

    public static Lazy<ITextEmbedder> Embedder { get; } = new(() =>
        new AzureOpenAiTextEmbedder(AzureOpenAiClients.CreateEmbeddingGenerator(Options, Credential)));

    public static string AssistantDeployment =>
        Environment.GetEnvironmentVariable("ShoppingAssistant__Deployment") is { Length: > 0 } deployment ? deployment : "shopping-assistant";

    public static Lazy<IAssistantModel> Assistant { get; } = new(() =>
        new AzureOpenAiAssistantModel(AzureOpenAiClients.CreateAssistantChatClient(Options.Endpoint!, AssistantDeployment, Credential)));

    private static SemanticSearchOptions Read()
    {
        var options = new SemanticSearchOptions();
        if (Environment.GetEnvironmentVariable("SemanticSearch__Endpoint") is { Length: > 0 } endpoint)
            options.Endpoint = new Uri(endpoint);
        if (Environment.GetEnvironmentVariable("SemanticSearch__Deployment") is { Length: > 0 } deployment)
            options.Deployment = deployment;
        if (Environment.GetEnvironmentVariable("SemanticSearch__MaxDistance") is { Length: > 0 } maxDistance)
            options.MaxDistance = double.Parse(maxDistance, CultureInfo.InvariantCulture);
        return options;
    }
}

/// <summary>Runs only against a configured model; otherwise skipped with the reason.</summary>
public sealed class RealModelTheoryAttribute : TheoryAttribute
{
    public RealModelTheoryAttribute()
    {
        if (!RealModel.IsConfigured)
            Skip = "Set SemanticSearch__Endpoint (and sign in with az login) to check the search against the real model.";
    }
}

/// <summary>Runs only against a configured model; otherwise skipped with the reason.</summary>
public sealed class RealModelFactAttribute : FactAttribute
{
    public RealModelFactAttribute()
    {
        if (!RealModel.IsConfigured)
            Skip = "Set SemanticSearch__Endpoint (and sign in with az login) to check the search against the real model.";
    }
}
