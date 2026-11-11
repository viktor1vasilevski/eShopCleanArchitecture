using eShopMonolith.Application.Interfaces;
using eShopMonolith.Domain.Constants;
using eShopMonolith.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;

namespace eShopMonolith.Infrastructure.Services;

/// <summary>
/// Asks Identity on every call (no cache): taking the admin role away from the user, locking or deleting the
/// account closes the MCP endpoint with the very next request.
/// </summary>
internal sealed class AdminLookup(UserManager<AppUser> userManager) : IAdminLookup
{
    public async Task<string?> FindAdminUserIdAsync(string email, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(email) || await userManager.FindByEmailAsync(email) is not { } user)
            return null;

        if (!await userManager.IsInRoleAsync(user, Roles.Admin) || await userManager.IsLockedOutAsync(user))
            return null;

        return user.Id;
    }
}
