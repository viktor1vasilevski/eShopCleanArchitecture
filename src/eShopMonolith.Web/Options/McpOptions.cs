namespace eShopMonolith.Web.Options;

/// <summary>
/// Bound from <c>Mcp</c>. Off by default; Bicep switches it on in Azure. Not a secret: the only way in is an OAuth
/// token from a sign-in with the second factor.
/// </summary>
public sealed class McpOptions
{
    public const string SectionName = "Mcp";

    /// <summary>The retired API key: read only to warn when it is left in Key Vault.</summary>
    public const string RetiredApiKeySetting = $"{SectionName}:ApiKey";

    public bool Enabled { get; set; }
}
