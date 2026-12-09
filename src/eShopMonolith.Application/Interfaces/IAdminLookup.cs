namespace eShopMonolith.Application.Interfaces;

/// <summary>For callers without a sign-in cookie: the MCP endpoint with an OAuth token.</summary>
public interface IAdminLookup
{
    /// <summary>
    /// In the <c>Admin</c> role, not locked out, 2FA on. Asked on every call, so taking any of it away closes the
    /// endpoint at once, also for a token that is still valid.
    /// </summary>
    Task<bool> IsActiveAdminAsync(string userId, CancellationToken cancellationToken = default);
}
