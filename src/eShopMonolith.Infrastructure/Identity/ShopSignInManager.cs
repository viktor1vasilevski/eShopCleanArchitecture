using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace eShopMonolith.Infrastructure.Identity;

/// <summary>
/// A browser counts as "remembered" only while its cookie carries the <b>current</b> security stamp. Identity checks
/// that only after the validation interval, so a browser remembered a minute before "Forget remembered devices" would
/// still skip the code.
/// </summary>
internal sealed class ShopSignInManager(
    UserManager<AppUser> userManager,
    IHttpContextAccessor contextAccessor,
    IUserClaimsPrincipalFactory<AppUser> claimsFactory,
    IOptions<IdentityOptions> optionsAccessor,
    ILogger<SignInManager<AppUser>> logger,
    IAuthenticationSchemeProvider schemes,
    IUserConfirmation<AppUser> confirmation)
    : SignInManager<AppUser>(userManager, contextAccessor, claimsFactory, optionsAccessor, logger, schemes, confirmation)
{
    public override async Task<bool> IsTwoFactorClientRememberedAsync(AppUser user)
    {
        var remembered = (await Context.AuthenticateAsync(IdentityConstants.TwoFactorRememberMeScheme)).Principal;
        if (remembered is null || remembered.FindFirstValue(ClaimTypes.Name) != await UserManager.GetUserIdAsync(user))
            return false;

        var stamp = remembered.FindFirstValue(Options.ClaimsIdentity.SecurityStampClaimType);
        return !string.IsNullOrEmpty(stamp) && stamp == await UserManager.GetSecurityStampAsync(user);
    }
}
