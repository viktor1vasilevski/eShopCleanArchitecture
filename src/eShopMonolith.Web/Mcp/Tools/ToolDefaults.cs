namespace eShopMonolith.Web.Mcp.Tools;

internal static class ToolDefaults
{
    /// <summary>
    /// Default page size of the list tools. Larger than the admin pages' 20: a model reads a page at once, and fewer
    /// round trips mean fewer tool calls. The use cases still clamp it to their own maximum (100).
    /// </summary>
    public const int PageSize = 50;
}
