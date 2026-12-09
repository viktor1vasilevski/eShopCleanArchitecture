using eShopMonolith.Application.Responses.Account;
using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Interfaces;

/// <summary>
/// The apps the admin connected to the MCP endpoint over OAuth. Every change is a security event. Over OpenIddict's
/// authorization store.
/// </summary>
public interface IMcpConnections
{
    /// <summary>For the consent page; <c>null</c> for an unknown client id.</summary>
    Task<string?> GetClientNameAsync(string clientId, CancellationToken cancellationToken = default);

    /// <summary>
    /// A permanent authorization that every token of the connection belongs to. One connection per app: one with
    /// exactly these scopes is reused, others are revoked.
    /// </summary>
    Task<string> ApproveAsync(string userId, string clientId, IReadOnlyCollection<string> scopes, CancellationToken cancellationToken = default);

    /// <summary>The user's valid connections, newest first.</summary>
    Task<IReadOnlyList<ConnectedAppResponse>> ListAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>With every token issued under it. Someone else's connection is <c>CommonErrors.NotFound</c>.</summary>
    Task<Result> RevokeAsync(string userId, string connectionId, CancellationToken cancellationToken = default);
}
