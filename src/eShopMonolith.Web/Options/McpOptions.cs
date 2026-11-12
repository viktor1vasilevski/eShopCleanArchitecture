namespace eShopMonolith.Web.Options;

/// <summary>
/// Bound from <c>Mcp</c> (User Secrets locally, Key Vault in Azure: <c>Mcp--ApiKey</c>, <c>Mcp--AdminUserEmail</c>).
/// The MCP endpoint (<c>/mcp</c>, Phase 11) exists only when both are set and the key is long enough.
/// </summary>
public sealed class McpOptions
{
    public const string SectionName = "Mcp";

    /// <summary>
    /// The key is a login without a second factor, so a short one is refused: 32 characters of a random base64 string
    /// are 192 bits – out of reach for guessing.
    /// </summary>
    public const int MinApiKeyLength = 32;

    /// <summary>The shared secret a caller sends as <c>Authorization: Bearer …</c> or <c>X-Api-Key</c>. Never logged.</summary>
    public string? ApiKey { get; set; }

    /// <summary>The e-mail of the existing admin user every valid call runs as. Personal data: never logged.</summary>
    public string? AdminUserEmail { get; set; }

    /// <summary>No key at all: the feature is simply switched off (the normal state for an installation without MCP).</summary>
    public bool IsSwitchedOff => string.IsNullOrWhiteSpace(ApiKey);

    /// <summary>
    /// Why the endpoint cannot be enabled although a key is set, or <c>null</c> if everything is fine. Names the
    /// setting, never its value.
    /// </summary>
    public string? Problem => this switch
    {
        { IsSwitchedOff: true } => null,
        { ApiKey.Length: < MinApiKeyLength } => $"{SectionName}:ApiKey is shorter than {MinApiKeyLength} characters.",
        _ when string.IsNullOrWhiteSpace(AdminUserEmail) => $"{SectionName}:AdminUserEmail is not set.",
        _ => null,
    };

    public bool IsEnabled => !IsSwitchedOff && Problem is null;
}
