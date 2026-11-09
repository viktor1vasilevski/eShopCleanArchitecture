using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;

namespace eShopMonolith.Web.Extensions;

/// <summary>One-time messages shown on the next page after a redirect (Post/Redirect/Get), in the shop and the admin area.</summary>
public static class TempDataKeys
{
    public const string StatusMessage = "StatusMessage";
    public const string ErrorMessage = "ErrorMessage";

    public static void SetStatusMessage(this ITempDataDictionary tempData, string message) => tempData[StatusMessage] = message;

    public static void SetErrorMessage(this ITempDataDictionary tempData, string message) => tempData[ErrorMessage] = message;

    /// <summary>Redirects to <paramref name="returnUrl"/> only if it is local (prevents open redirects).</summary>
    public static IActionResult RedirectToLocal(this Controller controller, string? returnUrl, Func<IActionResult> fallback) =>
        !string.IsNullOrEmpty(returnUrl) && controller.Url.IsLocalUrl(returnUrl)
            ? controller.LocalRedirect(returnUrl)
            : fallback();
}
