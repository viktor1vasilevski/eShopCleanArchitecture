using System.Reflection;
using eShopMonolith.Domain.Constants;
using eShopMonolith.Web.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace eShopMonolith.Web.Areas.Admin.Controllers;

/// <summary>
/// The Admin role <b>and</b> a second factor (or a remembered device): a password alone opens only the 2FA set-up page.
/// </summary>
[Area("Admin")]
[Authorize(Roles = Roles.Admin)]
public abstract class AdminControllerBase : Controller
{
    protected bool SignedInWithSecondFactor => User.SignedInWithSecondFactor();

    /// <summary>Without a second factor, to the set-up page (<see cref="AllowWithoutSecondFactorAttribute"/>).</summary>
    public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (!SignedInWithSecondFactor && GetType().GetCustomAttribute<AllowWithoutSecondFactorAttribute>() is null)
        {
            context.Result = RedirectToAction("Index", "TwoFactor", new { area = "Admin" });
            return;
        }

        await next();
    }

    /// <summary>On the next page (TempData survives the redirect).</summary>
    protected void SetStatusMessage(string message) => TempData.SetStatusMessage(message);

    /// <summary>On the next page (TempData survives the redirect).</summary>
    protected void SetErrorMessage(string message) => TempData.SetErrorMessage(message);

    /// <summary>Only a local URL (no open redirect); otherwise Index.</summary>
    protected IActionResult RedirectToLocalOrIndex(string? returnUrl) =>
        this.RedirectToLocal(returnUrl, () => RedirectToAction("Index"));
}
