namespace eShopMonolith.Infrastructure.Options;

/// <summary>
/// Where the OAuth-protected MCP endpoint lives (Phase 22), set by the host from <c>Shop:PublicBaseUrl</c>. The
/// resource is what a token is for (RFC 8707): a token issued for it works nowhere else, and one for anything else
/// does not work here. <c>null</c> (MCP switched off): no clients are seeded.
/// </summary>
public sealed class OAuthOptions
{
    /// <summary>The MCP endpoint's URL exactly as the owner enters it in Claude, e.g. <c>https://app.example/mcp</c>.</summary>
    public Uri? Resource { get; set; }
}
