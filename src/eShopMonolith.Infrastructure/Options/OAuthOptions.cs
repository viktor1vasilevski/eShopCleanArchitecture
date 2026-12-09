namespace eShopMonolith.Infrastructure.Options;

/// <summary>
/// Set by the host from <c>Shop:PublicBaseUrl</c>. A token is for one resource (RFC 8707) and works nowhere else.
/// <c>null</c> (MCP off): no clients are seeded.
/// </summary>
public sealed class OAuthOptions
{
    /// <summary>Exactly as entered in Claude, e.g. <c>https://app.example/mcp</c>.</summary>
    public Uri? Resource { get; set; }
}
