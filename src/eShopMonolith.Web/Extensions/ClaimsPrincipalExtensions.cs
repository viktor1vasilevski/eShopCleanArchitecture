using System.Security.Claims;
using eShopMonolith.Application.Constants;
using eShopMonolith.Domain.Constants;
using eShopMonolith.Infrastructure.Identity;

namespace eShopMonolith.Web.Extensions;

public static class ClaimsPrincipalExtensions
{
    /// <summary><c>null</c> when not signed in.</summary>
    public static string? GetUserId(this ClaimsPrincipal user) => user.FindFirstValue(ClaimTypes.NameIdentifier);

    /// <summary>The display name, or the user name (e-mail) for accounts without one, such as the admin.</summary>
    public static string? GetDisplayName(this ClaimsPrincipal user) =>
        user.FindFirstValue(AppClaimTypes.DisplayName) ?? user.Identity?.Name;

    public static bool IsCustomer(this ClaimsPrincipal user) => user.IsInRole(Roles.Customer);

    /// <summary>
    /// <c>amr</c> is <c>mfa</c>, or a password on a remembered browser. The admin area and the consent page require it.
    /// </summary>
    public static bool SignedInWithSecondFactor(this ClaimsPrincipal user) =>
        user.HasClaim(AuthenticationMethods.ClaimType, AuthenticationMethods.MultiFactor)
        || user.HasClaim(AuthenticationMethods.ClaimType, AuthenticationMethods.RememberedDevice);
}
