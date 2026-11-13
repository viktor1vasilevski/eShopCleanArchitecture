namespace eShopMonolith.Application.Auditing;

/// <summary>Through which door a change came in. No member uses 0.</summary>
public enum AuditChannel
{
    /// <summary>A page of the shop or of the admin area, in a browser.</summary>
    Web = 1,

    /// <summary>The MCP endpoint – the admin through the Claude app.</summary>
    Mcp = 2,

    /// <summary>Not a request: the outbox sender, the retention jobs, start-up seeding.</summary>
    Background = 3,
}
