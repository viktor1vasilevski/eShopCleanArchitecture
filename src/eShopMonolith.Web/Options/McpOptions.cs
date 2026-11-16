namespace eShopMonolith.Web.Options;

/// <summary>
/// Bound from <c>Mcp</c>. Whether the MCP endpoint (<c>/mcp</c>, Phase 11) and its OAuth authorization server (Phase 22)
/// exist. Off by default; Bicep switches it on in Azure (<c>Mcp__Enabled</c>), <c>appsettings.Development.json</c>
/// locally. Not a secret: since Phase 25 the only way in is an OAuth token from a sign-in with the second factor.
/// </summary>
public sealed class McpOptions
{
    public const string SectionName = "Mcp";

    /// <summary>The setting of the API key that Phase 25 removed. Still read, only to warn when it is left in Key Vault.</summary>
    public const string RetiredApiKeySetting = $"{SectionName}:ApiKey";

    public bool Enabled { get; set; }
}
