namespace eShopMonolith.Infrastructure.Options;

/// <summary>
/// Bound from <c>SemanticSearch</c>. With <see cref="Endpoint"/>: the shop's search also finds products by meaning
/// (Azure OpenAI, managed identity); without it the search is by name only.
/// </summary>
public sealed class SemanticSearchOptions
{
    public const string SectionName = "SemanticSearch";

    /// <summary>The Azure OpenAI endpoint, e.g. https://oai-eshopmonolith-dev-abc123.openai.azure.com/.</summary>
    public Uri? Endpoint { get; set; }

    /// <summary>The name of the embedding model's deployment.</summary>
    public string Deployment { get; set; } = "text-embedding-3-small";

    /// <summary>
    /// The largest cosine distance (0 = same meaning, 2 = opposite) at which a product still counts as a match. Measured
    /// with the search quality check (<c>docs/testing.md</c>); a nearest product always exists, so without a limit
    /// every search would return the whole shop.
    /// </summary>
    public double MaxDistance { get; set; } = 0.70;

    public bool IsConfigured => Endpoint is not null;
}
