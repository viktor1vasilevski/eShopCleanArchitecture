using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace eShopMonolith.Infrastructure.Identity;

/// <summary>
/// Identity's sign-in manager with one stricter answer: a browser counts as "remembered" (Phase 17) only while its
/// remember cookie carries the user's <b>current</b> security stamp.
/// <para>
/// Identity checks that stamp itself, but only for a cookie older than the validation interval (5 minutes here): a
/// browser remembered a minute before "Forget remembered devices", a password change or an authenticator reset would
/// still skip the code. Comparing on every password sign-in closes that gap for one small read of the user's stamp.
/// </para>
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
