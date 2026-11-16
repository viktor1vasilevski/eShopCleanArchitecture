using eShopMonolith.Application.Responses.Account;
using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Interfaces;

/// <summary>
/// The apps the admin connected to the MCP endpoint over OAuth (Phase 22): approving one, listing them ("Connected
/// apps") and revoking one. Every change is a security event in the audit trail. Implemented in Infrastructure over
/// OpenIddict's authorization store.
/// </summary>
public interface IMcpConnections
{
    /// <summary>The name of a registered client for the consent page, or <c>null</c> for an unknown client id.</summary>
    Task<string?> GetClientNameAsync(string clientId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records the admin's approval of <paramref name="clientId"/> for <paramref name="scopes"/> – a permanent
    /// authorization, which every token of this connection belongs to – and returns its id. One connection per app
    /// (Phase 25): an existing one with exactly these scopes is reused; existing ones with other scopes are revoked
    /// and replaced.
    /// </summary>
    Task<string> ApproveAsync(string userId, string clientId, IReadOnlyCollection<string> scopes, CancellationToken cancellationToken = default);

    /// <summary>The user's valid connections, newest first.</summary>
    Task<IReadOnlyList<ConnectedAppResponse>> ListAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Revokes the connection and every token issued under it: the next call of that app is refused. Only the user's
    /// own connections; anything else is <c>CommonErrors.NotFound</c>.
    /// </summary>
    Task<Result> RevokeAsync(string userId, string connectionId, CancellationToken cancellationToken = default);
}
