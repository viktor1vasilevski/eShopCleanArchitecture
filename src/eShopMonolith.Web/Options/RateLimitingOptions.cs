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
}

public static class RateLimitPolicies
{
    public const string Auth = "auth";
    public const string Reviews = "reviews";
    public const string Orders = "orders";
    public const string Mcp = "mcp";
}
