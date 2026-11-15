namespace eShopMonolith.Web.Options;

/// <summary>
/// Bound from <c>Health</c>. Who may ask the readiness probe <c>/health/ready</c> (Phase 19). Every call opens a
/// database connection, so an open probe would let anyone keep the serverless database awake – and billed.
/// </summary>
public sealed class ReadinessOptions
{
    public const string SectionName = "Health";

    /// <summary>The header a caller sends the key in.</summary>
    public const string KeyHeader = "X-Health-Key";

    /// <summary>
    /// The key a caller of <c>/health/ready</c> must send. In Azure the pipeline makes a new random one for every
    /// deployment and Bicep sets it (<c>Health__ReadyKey</c>); the smoke test sends it. Not set (locally, tests): the
    /// probe is open.
    /// </summary>
    public string? ReadyKey { get; set; }

    public bool RequiresKey => !string.IsNullOrWhiteSpace(ReadyKey);
}
