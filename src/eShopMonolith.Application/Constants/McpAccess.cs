namespace eShopMonolith.Application.Constants;

/// <summary>The OAuth clients and scopes of the MCP endpoint, shared by the seeding, the authorization and the tools.</summary>
public static class McpAccess
{
    /// <summary>The read-only tools (<c>ReadOnly = true</c>): lists and <c>Get…</c>.</summary>
    public const string ReadScope = "mcp:read";

    /// <summary>Every other tool: creating, changing, shipping, cancelling.</summary>
    public const string WriteScope = "mcp:write";

    /// <summary>One claim per scope.</summary>
    public const string ScopeClaimType = "scope";

    /// <summary>
    /// claude.ai, Claude Desktop and the mobile apps share one callback. A public client with PKCE (no secret).
    /// </summary>
    public const string ClaudeAiClientId = "claude-ai";
    public const string ClaudeAiRedirectUri = "https://claude.ai/api/mcp/auth_callback";

    /// <summary>
    /// A loopback redirect on a fixed port (<c>--callback-port 33418</c>), so the redirect URIs can be matched exactly.
    /// </summary>
    public const string ClaudeCodeClientId = "claude-code";
    public const int ClaudeCodeCallbackPort = 33418;
    public static readonly string[] ClaudeCodeRedirectUris =
    [
        $"http://localhost:{ClaudeCodeCallbackPort}/callback",
        $"http://127.0.0.1:{ClaudeCodeCallbackPort}/callback",
    ];
}
