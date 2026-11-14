using System.Reflection;
using eShopMonolith.Application.Constants;
using eShopMonolith.Domain.Constants;
using eShopMonolith.Web.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace eShopMonolith.Web.Areas.Admin.Controllers;

/// <summary>
/// Base class for every controller in the Admin area. Requires the Admin role <b>and</b> a session that signed in with a
/// second factor (Phase 16) or on a remembered device (Phase 17): a password alone opens nothing here except the
/// two-factor set-up page.
/// </summary>
[Area("Admin")]
[Authorize(Roles = Roles.Admin)]
public abstract class AdminControllerBase : Controller
{
    /// <summary>
    /// Whether this session signed in with password and code (Identity's <c>amr</c> claim is <c>mfa</c>) – or with the
    /// password on a browser that entered the code earlier and was told to remember it (Phase 17).
    /// </summary>
    protected bool SignedInWithSecondFactor =>
        User.HasClaim(AuthenticationMethods.ClaimType, AuthenticationMethods.MultiFactor)
        || User.HasClaim(AuthenticationMethods.ClaimType, AuthenticationMethods.RememberedDevice);

    /// <summary>
    /// Runs before every admin action (after authorization): without a second factor, the admin is sent to set it up –
    /// unless the controller is the set-up page itself (<see cref="AllowWithoutSecondFactorAttribute"/>).
    /// </summary>
    public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (!SignedInWithSecondFactor && GetType().GetCustomAttribute<AllowWithoutSecondFactorAttribute>() is null)
        {
            context.Result = RedirectToAction("Index", "TwoFactor", new { area = "Admin" });
            return;
        }

        await next();
    }

    /// <summary>Shows a success message on the next page (survives the redirect via TempData).</summary>
    protected void SetStatusMessage(string message) => TempData.SetStatusMessage(message);

    /// <summary>Shows an error message on the next page (survives the redirect via TempData).</summary>
    protected void SetErrorMessage(string message) => TempData.SetErrorMessage(message);

    /// <summary>Redirects to <paramref name="returnUrl"/> if it is local (prevents open redirects), otherwise to Index.</summary>
    protected IActionResult RedirectToLocalOrIndex(string? returnUrl) =>
        this.RedirectToLocal(returnUrl, () => RedirectToAction("Index"));
}
