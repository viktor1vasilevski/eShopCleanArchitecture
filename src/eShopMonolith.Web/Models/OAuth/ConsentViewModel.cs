namespace eShopMonolith.Web.Models.OAuth;

/// <summary>The OAuth consent page (Phase 22): who asks, where the answer goes, for which rights.</summary>
public sealed class ConsentViewModel
{
    public required string ClientName { get; init; }

    /// <summary>
    /// The host the browser is sent back to with the code (e.g. <c>claude.ai</c>). The MCP authorization specification
    /// requires showing it: an app can only be trusted as much as where its tokens end up.
    /// </summary>
    public required string RedirectHost { get; init; }

    /// <summary>Whether the client asked for <c>mcp:write</c>; only then is "Allow changes" offered.</summary>
    public required bool AsksForChanges { get; init; }

    /// <summary>The authorization request's parameters, posted back unchanged as hidden fields with the decision.</summary>
    public required IReadOnlyList<KeyValuePair<string, string>> RequestParameters { get; init; }
}
