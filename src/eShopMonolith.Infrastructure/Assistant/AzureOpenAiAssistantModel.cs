using System.ClientModel;
using System.ComponentModel;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Assistant;
using eShopMonolith.Application.Responses.Assistant;
using Microsoft.Extensions.AI;

namespace eShopMonolith.Infrastructure.Assistant;

/// <summary>
/// Through <see cref="IChatClient"/>, so another provider is a registration, not a rewrite. The answer comes back as
/// JSON in a fixed shape (structured output), so the shop can check every product before showing it.
/// </summary>
internal sealed class AzureOpenAiAssistantModel(IChatClient chatClient) : IAssistantModel
{
    public const int MaxOutputTokens = 600;

    /// <summary>The error code Azure OpenAI returns when its content filter refuses a prompt.</summary>
    private const string ContentFilter = "content_filter";

    public bool IsEnabled => true;

    public async Task<AssistantModelReply> ReplyAsync(
        IReadOnlyList<AssistantTurn> conversation, IAssistantTools tools, CancellationToken cancellationToken = default)
    {
        var refs = new References();
        var options = new ChatOptions
        {
            Instructions = AssistantInstructions.Text,
            MaxOutputTokens = MaxOutputTokens,
            // Chat Completions takes tools from a reasoning model only without reasoning (AzureOpenAiClients).
            Reasoning = new ReasoningOptions { Effort = ReasoningEffort.None },
            Tools = ToolsFor(tools, refs),
        };
        var messages = conversation
            .Select(t => new ChatMessage(t.Speaker == AssistantSpeaker.Customer ? ChatRole.User : ChatRole.Assistant, t.Text))
            .ToList();

        ChatResponse<Answer> response;
        try
        {
            response = await chatClient.GetResponseAsync<Answer>(messages, options, useJsonSchemaResponseFormat: true, cancellationToken);
        }
        catch (ClientResultException ex) when (ex.Status == 400 && ex.Message.Contains(ContentFilter, StringComparison.Ordinal))
        {
            return AssistantModelReply.Filtered; // Azure's content filter refused the prompt itself
        }

        if (response.FinishReason == ChatFinishReason.ContentFilter)
            return AssistantModelReply.Filtered;
        if (!response.TryGetResult(out var answer) || answer is null)
            throw new InvalidOperationException("The model's answer was not in the expected shape.");

        var productIds = (answer.Products ?? [])
            .Select(refs.Resolve)
            .OfType<Guid>()
            .Distinct()
            .ToList();

        return new AssistantModelReply(
            answer.Text ?? string.Empty,
            productIds,
            response.Usage?.InputTokenCount ?? 0,
            response.Usage?.OutputTokenCount ?? 0);
    }

    private static List<AITool> ToolsFor(IAssistantTools tools, References refs) =>
    [
        AIFunctionFactory.Create(
            async (
                [Description("A kind of product, in a few English words.")] string query,
                [Description("Only this category: a ref from list_categories (C1, C2…).")] string? category,
                [Description("The most the customer will pay, in the shop's currency.")] decimal? maxPrice,
                [Description("Only products in stock.")] bool inStockOnly,
                CancellationToken cancellationToken) =>
            {
                Guid? categoryId = null;
                if (!string.IsNullOrWhiteSpace(category) && (categoryId = refs.Resolve(category)) is null)
                    return [];

                var found = await tools.SearchProductsAsync(query, categoryId, maxPrice, inStockOnly, cancellationToken);
                return found.Select(p => ProductView.Of(p, refs)).ToList();
            },
            "search_products",
            $"Searches the shop's products by meaning and by name. At most {IAssistantTools.MaxSearchResults}, best first, each with the price the customer pays today."),
        AIFunctionFactory.Create(
            async ([Description("A product's ref from search_products (P1, P2…).")] string product, CancellationToken cancellationToken) =>
                refs.Resolve(product) is { } id && await tools.GetProductAsync(id, cancellationToken) is { } found
                    ? ProductView.Of(found, refs)
                    : null,
            "get_product",
            "One product's details, or null if the shop does not offer it."),
        AIFunctionFactory.Create(
            async (CancellationToken cancellationToken) =>
                (await tools.ListCategoriesAsync(cancellationToken))
                    .Select(c => new CategoryView(refs.ForCategory(c.Id), c.Name, c.ProductCount))
                    .ToList(),
            "list_categories",
            "The shop's categories, with the number of products in each."),
    ];

    /// <summary>The fixed shape of the model's answer.</summary>
    private sealed record Answer(
        [property: Description("The answer to the customer: plain text, in the customer's language.")] string? Text,
        [property: Description("Refs of the suggested products (P1, P2…), best first, at most 5, only refs a tool returned.")] IReadOnlyList<string>? Products);

    /// <summary>What the model sees of a product: a short ref instead of the id.</summary>
    private sealed record ProductView(string Ref, string Name, string Category, string? Description, decimal Price, bool InStock, double? Rating)
    {
        public static ProductView Of(AssistantProduct p, References refs) =>
            new(refs.ForProduct(p.Id), p.Name, p.Category, p.Description, p.Price, p.IsInStock, p.RatingAverage);
    }

    private sealed record CategoryView(string Ref, string Name, int Products);

    /// <summary>
    /// Short refs (P1, P2…, C1…) for the ids the tools return in one message: models copy 36-character ids badly, and
    /// a ref the shop never gave out resolves to nothing.
    /// </summary>
    private sealed class References
    {
        private readonly Dictionary<Guid, string> byId = [];
        private readonly Dictionary<string, Guid> byRef = new(StringComparer.OrdinalIgnoreCase);
        private int products, categories;

        public string ForProduct(Guid id) => For(id, () => $"P{++products}");

        public string ForCategory(Guid id) => For(id, () => $"C{++categories}");

        public Guid? Resolve(string? reference) =>
            reference is not null && byRef.TryGetValue(reference.Trim(), out var id) ? id : null;

        private string For(Guid id, Func<string> next)
        {
            lock (byId) // the model may call several tools at once
            {
                if (byId.TryGetValue(id, out var existing))
                    return existing;

                var reference = next();
                byId[id] = reference;
                byRef[reference] = id;
                return reference;
            }
        }
    }
}
