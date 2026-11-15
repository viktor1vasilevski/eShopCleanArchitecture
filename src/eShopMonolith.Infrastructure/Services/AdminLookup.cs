using eShopMonolith.Application.Interfaces;
using eShopMonolith.Domain.Constants;
using eShopMonolith.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;

namespace eShopMonolith.Infrastructure.Services;

/// <summary>
/// Asks Identity on every call (no cache): taking the admin role away from the user, locking or deleting the
/// account – or turning its two-factor sign-in off – closes the MCP endpoint with the very next request.
/// </summary>
internal sealed class AdminLookup(UserManager<AppUser> userManager) : IAdminLookup
{
    public async Task<string?> FindAdminUserIdAsync(string email, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(email) || await userManager.FindByEmailAsync(email) is not { } user)
            return null;

        return await IsActiveAdminAsync(user) ? user.Id : null;
    }

    public async Task<bool> IsActiveAdminAsync(string userId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return !string.IsNullOrWhiteSpace(userId)
            && await userManager.FindByIdAsync(userId) is { } user
            && await IsActiveAdminAsync(user);
    }

    private async Task<bool> IsActiveAdminAsync(AppUser user) =>
        await userManager.IsInRoleAsync(user, Roles.Admin)
        && !await userManager.IsLockedOutAsync(user)
        // The admin area needs a second factor; neither the API key nor a token may be a way around it (Phase 16, C8).
        && await userManager.GetTwoFactorEnabledAsync(user);
}
