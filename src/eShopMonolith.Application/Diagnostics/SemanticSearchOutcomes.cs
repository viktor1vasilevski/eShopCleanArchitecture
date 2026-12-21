namespace eShopMonolith.Application.Diagnostics;

/// <summary>Values of the <c>outcome</c> tag of <c>shop.search.semantic</c> (<see cref="ShopMetrics"/>).</summary>
public static class SemanticSearchOutcomes
{
    /// <summary>The search text got a vector: the results include products close in meaning.</summary>
    public const string Used = "used";

    /// <summary>No model is configured: search by name only.</summary>
    public const string Skipped = "skipped";

    /// <summary>The model failed or was too slow: search by name only, for this search.</summary>
    public const string Failed = "failed";
}
