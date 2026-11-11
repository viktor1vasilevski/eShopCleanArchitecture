namespace eShopMonolith.Application.Interfaces;

/// <summary>
/// Finds an administrator by e-mail, for callers that do not sign in with a password (the MCP endpoint, Phase 11:
/// a valid API key runs as one configured admin). Implemented in Infrastructure, because it needs Identity.
/// </summary>
public interface IAdminLookup
{
    /// <summary>
    /// The Identity user id of the user with this e-mail – only if the user exists, is in the <c>Admin</c> role and
    /// is not locked out. Otherwise <c>null</c>.
    /// </summary>
    Task<string?> FindAdminUserIdAsync(string email, CancellationToken cancellationToken = default);
}
