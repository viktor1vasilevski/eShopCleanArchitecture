using System.Security.Claims;
using eShopMonolith.Infrastructure.Context;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace eShopMonolith.Infrastructure.Identity;

/// <summary>
/// Puts the customer's display name into the sign-in cookie, so the header can show it without a database call.
/// The name lives on the <c>Customer</c> entity; the admin has none and is shown by e-mail.
/// </summary>
internal sealed class AppClaimsPrincipalFactory(
    UserManager<AppUser> userManager,
    RoleManager<IdentityRole> roleManager,
    IOptions<IdentityOptions> options,
    AppDbContext db)
    : UserClaimsPrincipalFactory<AppUser, IdentityRole>(userManager, roleManager, options)
{
    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(AppUser user)
    {
        var identity = await base.GenerateClaimsAsync(user);

        var displayName = await db.Customers
            .Where(c => c.UserId == user.Id)
            .Select(c => c.DisplayName.Value)
            .SingleOrDefaultAsync();
        if (!string.IsNullOrEmpty(displayName))
            identity.AddClaim(new Claim(AppClaimTypes.DisplayName, displayName));

        return identity;
    }
}
