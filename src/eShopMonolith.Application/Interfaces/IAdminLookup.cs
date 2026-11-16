namespace eShopMonolith.Application.Interfaces;

/// <summary>
/// Asks whether a user is still an active administrator, for callers that do not sign in with a cookie (the MCP endpoint
/// with an OAuth token). Implemented in Infrastructure, because it needs Identity.
/// </summary>
public interface IAdminLookup
{
    /// <summary>
    /// Whether the user with this id is still an admin who may use the MCP endpoint – in the <c>Admin</c> role, not
    /// locked out, with two-factor sign-in on. Asked on every call with an OAuth token (Phase 22), so taking any of it
    /// away closes the endpoint with the next call, also for a token that is still valid.
    /// </summary>
    Task<bool> IsActiveAdminAsync(string userId, CancellationToken cancellationToken = default);
}
