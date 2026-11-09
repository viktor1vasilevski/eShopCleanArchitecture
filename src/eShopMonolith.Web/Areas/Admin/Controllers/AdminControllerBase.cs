using eShopMonolith.Domain.Constants;
using eShopMonolith.Web.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace eShopMonolith.Web.Areas.Admin.Controllers;

/// <summary>Base class for every controller in the Admin area. Requires the Admin role.</summary>
[Area("Admin")]
[Authorize(Roles = Roles.Admin)]
public abstract class AdminControllerBase : Controller
{
    /// <summary>Shows a success message on the next page (survives the redirect via TempData).</summary>
    protected void SetStatusMessage(string message) => TempData.SetStatusMessage(message);

    /// <summary>Shows an error message on the next page (survives the redirect via TempData).</summary>
    protected void SetErrorMessage(string message) => TempData.SetErrorMessage(message);

    /// <summary>Redirects to <paramref name="returnUrl"/> if it is local (prevents open redirects), otherwise to Index.</summary>
    protected IActionResult RedirectToLocalOrIndex(string? returnUrl) =>
        this.RedirectToLocal(returnUrl, () => RedirectToAction("Index"));
}
