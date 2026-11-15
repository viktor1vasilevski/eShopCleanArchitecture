using System.Security.Claims;
using eShopMonolith.Application.Constants;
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

    /// <summary>
    /// Whether this session signed in with password and code (Identity's <c>amr</c> claim is <c>mfa</c>) – or with the
    /// password on a browser that entered the code earlier and was told to remember it (Phase 17). The admin area and
    /// the OAuth consent page (Phase 22) require it.
    /// </summary>
    public static bool SignedInWithSecondFactor(this ClaimsPrincipal user) =>
        user.HasClaim(AuthenticationMethods.ClaimType, AuthenticationMethods.MultiFactor)
        || user.HasClaim(AuthenticationMethods.ClaimType, AuthenticationMethods.RememberedDevice);
}
