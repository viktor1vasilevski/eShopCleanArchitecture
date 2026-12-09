using eShopMonolith.Application.Interfaces;
using eShopMonolith.Domain.Constants;
using eShopMonolith.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;

namespace eShopMonolith.Infrastructure.Services;

/// <summary>No cache: taking any of the admin's rights away closes the MCP endpoint with the very next request.</summary>
internal sealed class AdminLookup(UserManager<AppUser> userManager) : IAdminLookup
{
    public async Task<bool> IsActiveAdminAsync(string userId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return !string.IsNullOrWhiteSpace(userId)
            && await userManager.FindByIdAsync(userId) is { } user
            && await userManager.IsInRoleAsync(user, Roles.Admin)
            && !await userManager.IsLockedOutAsync(user)
            // The admin area needs a second factor; a token must not be a way around it.
            && await userManager.GetTwoFactorEnabledAsync(user);
    }
}
