namespace eShopMonolith.Web.Options;

/// <summary>Bound from <c>RateLimiting</c>. Requests per minute; defaults suit a person, not a script.</summary>
public sealed class RateLimitingOptions
{
    public const string SectionName = "RateLimiting";

    /// <summary>Login and registration attempts per IP address.</summary>
    public int AuthPermitLimit { get; set; } = 10;

    /// <summary>Review posts (create, edit, delete) per signed-in customer.</summary>
    public int ReviewPermitLimit { get; set; } = 10;

    /// <summary>Checkout attempts per signed-in customer.</summary>
    public int OrderPermitLimit { get; set; } = 10;

    /// <summary>Calls to the MCP endpoint (<c>/mcp</c>) per IP address. One sentence to Claude can be several tool calls.</summary>
    public int McpPermitLimit { get; set; } = 60;

    /// <summary>Messages to the shopping assistant per signed-in customer; each one is a paid call to a model.</summary>
    public int AssistantPermitLimit { get; set; } = 6;

    /// <summary>Searches in the shop per signed-in customer, otherwise per IP address; a page of results counts too.</summary>
    public int SearchPermitLimit { get; set; } = 30;

    /// <summary>Messages to the payment webhook per IP address; each one can be a question to PayPal.</summary>
    public int WebhookPermitLimit { get; set; } = 60;
}
