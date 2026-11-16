namespace eShopMonolith.Web.Mcp;

/// <summary>
/// Log messages of the MCP endpoint (source-generated). By design there is no parameter for a key, an e-mail address,
/// tool arguments or tool results: those can hold secrets and personal data (names, addresses, review texts).
/// </summary>
internal static partial class McpLog
{
    [LoggerMessage(Level = LogLevel.Information, Message = "MCP endpoint enabled at {Path}.")]
    public static partial void Enabled(ILogger logger, string path);

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "{Setting} is set but no longer used: MCP accepts OAuth tokens only (Phase 25). Delete the secret (Mcp--ApiKey, and Mcp--AdminUserEmail) from Key Vault.")]
    public static partial void RetiredApiKeyStillSet(ILogger logger, string setting);

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "MCP request rejected: the OAuth token is valid, but its user is no longer an admin with two-factor sign-in (or is locked out).")]
    public static partial void TokenOfInactiveAdmin(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "MCP tool {Tool} succeeded in {ElapsedMs} ms.")]
    public static partial void ToolSucceeded(ILogger logger, string tool, long elapsedMs);

    [LoggerMessage(Level = LogLevel.Warning, Message = "MCP tool {Tool} returned an error ({ErrorCode}) in {ElapsedMs} ms.")]
    public static partial void ToolReturnedError(ILogger logger, string tool, string errorCode, long elapsedMs);

    [LoggerMessage(Level = LogLevel.Error, Message = "MCP tool {Tool} threw {ExceptionType} after {ElapsedMs} ms.")]
    public static partial void ToolThrew(ILogger logger, string tool, string exceptionType, long elapsedMs);
}
