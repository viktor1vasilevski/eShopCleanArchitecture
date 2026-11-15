namespace eShopMonolith.Application.Constants;

/// <summary>
/// The OAuth clients and scopes of the MCP endpoint (Phase 22). Shared by the seeding (Infrastructure), the
/// authorization endpoint and the tools (Web).
/// </summary>
public static class McpAccess
{
    /// <summary>The read-only tools (<c>ReadOnly = true</c>): lists and <c>Get…</c>.</summary>
    public const string ReadScope = "mcp:read";

    /// <summary>Every other tool: creating, changing, shipping, cancelling.</summary>
    public const string WriteScope = "mcp:write";

    /// <summary>The claim type the scopes travel in on the MCP principal (one claim per scope).</summary>
    public const string ScopeClaimType = "scope";

    /// <summary>
    /// claude.ai on the web, Claude Desktop and the mobile apps share one callback. Typed by the owner in the custom
    /// connector's "Advanced settings" (OAuth Client ID; no secret – a public client with PKCE).
    /// </summary>
    public const string ClaudeAiClientId = "claude-ai";
    public const string ClaudeAiRedirectUri = "https://claude.ai/api/mcp/auth_callback";

    /// <summary>
    /// Claude Code runs the sign-in on the owner's machine with a loopback redirect. A fixed port, given to Claude Code
    /// with <c>--client-id claude-code --callback-port 33418</c>, so the redirect URIs can be matched exactly.
    /// </summary>
    public const string ClaudeCodeClientId = "claude-code";
    public const int ClaudeCodeCallbackPort = 33418;
    public static readonly string[] ClaudeCodeRedirectUris =
    [
        $"http://localhost:{ClaudeCodeCallbackPort}/callback",
        $"http://127.0.0.1:{ClaudeCodeCallbackPort}/callback",
    ];
}
