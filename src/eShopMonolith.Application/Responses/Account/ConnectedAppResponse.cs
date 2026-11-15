namespace eShopMonolith.Application.Responses.Account;

/// <summary>An app the admin connected to the MCP endpoint (Phase 22), for the "Connected apps" page.</summary>
public sealed record ConnectedAppResponse(string Id, string ClientName, IReadOnlyList<string> Scopes, DateTime? ConnectedAtUtc);
