namespace eShopMonolith.Web.Models.OAuth;

public sealed class ConsentViewModel
{
    public required string ClientName { get; init; }

    /// <summary>Required by the MCP specification: an app is only as trustworthy as where its tokens end up.</summary>
    public required string RedirectHost { get; init; }

    /// <summary>Whether the client asked for <c>mcp:write</c>; only then is "Allow changes" offered.</summary>
    public required bool AsksForChanges { get; init; }

    /// <summary>Posted back unchanged as hidden fields.</summary>
    public required IReadOnlyList<KeyValuePair<string, string>> RequestParameters { get; init; }
}
