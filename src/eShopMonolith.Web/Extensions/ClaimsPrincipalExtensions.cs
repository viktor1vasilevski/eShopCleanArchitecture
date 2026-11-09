using System.Security.Claims;
using eShopMonolith.Domain.Constants;
using eShopMonolith.Infrastructure.Identity;

namespace eShopMonolith.Web.Extensions;

public static class ClaimsPrincipalExtensions
{
    /// <summary>The Identity user id (NameIdentifier claim of the auth cookie), or <c>null</c> when not signed in.</summary>
    public static string? GetUserId(this ClaimsPrincipal user) => user.FindFirstValue(ClaimTypes.NameIdentifier);

    /// <summary>The display name, or the user name (e-mail) for accounts without one, such as the admin.</summary>
    public static string? GetDisplayName(this ClaimsPrincipal user) =>
        user.FindFirstValue(AppClaimTypes.DisplayName) ?? user.Identity?.Name;

    public static bool IsCustomer(this ClaimsPrincipal user) => user.IsInRole(Roles.Customer);
}
