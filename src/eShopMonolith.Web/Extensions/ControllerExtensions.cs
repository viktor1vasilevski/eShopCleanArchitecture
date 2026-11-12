using Microsoft.AspNetCore.Mvc;

namespace eShopMonolith.Web.Extensions;

public static class ControllerExtensions
{
    /// <summary>Redirects to <paramref name="returnUrl"/> only if it is local (prevents open redirects).</summary>
    public static IActionResult RedirectToLocal(this Controller controller, string? returnUrl, Func<IActionResult> fallback) =>
        !string.IsNullOrEmpty(returnUrl) && controller.Url.IsLocalUrl(returnUrl)
            ? controller.LocalRedirect(returnUrl)
            : fallback();
}
