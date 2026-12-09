namespace eShopMonolith.Web.Options;

/// <summary>
/// Bound from <c>Health</c>. An open readiness probe would let anyone keep the serverless database awake – and billed.
/// </summary>
public sealed class ReadinessOptions
{
    public const string SectionName = "Health";

    /// <summary>The header a caller sends the key in.</summary>
    public const string KeyHeader = "X-Health-Key";

    /// <summary>
    /// In Azure a new random one per deployment, sent by the smoke test. Not set (locally, tests): the probe is open.
    /// </summary>
    public string? ReadyKey { get; set; }

    public bool RequiresKey => !string.IsNullOrWhiteSpace(ReadyKey);
}
