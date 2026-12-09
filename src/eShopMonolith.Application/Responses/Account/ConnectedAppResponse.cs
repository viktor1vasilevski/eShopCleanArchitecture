namespace eShopMonolith.Application.Responses.Account;

/// <summary>An app the admin connected to the MCP endpoint.</summary>
public sealed record ConnectedAppResponse(string Id, string ClientName, IReadOnlyList<string> Scopes, DateTime? ConnectedAtUtc);
