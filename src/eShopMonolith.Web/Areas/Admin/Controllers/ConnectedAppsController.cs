using eShopMonolith.Application.Interfaces;
using eShopMonolith.Web.Extensions;
using Microsoft.AspNetCore.Mvc;

namespace eShopMonolith.Web.Areas.Admin.Controllers;

/// <summary>
/// Revoking ends the app's tokens at once: its next call is refused, without a deploy or a new key.
/// </summary>
public sealed class ConnectedAppsController(IMcpConnections connections) : AdminControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken) =>
        View(await connections.ListAsync(User.GetUserId()!, cancellationToken));

    [HttpPost]
    public async Task<IActionResult> Revoke(string id, CancellationToken cancellationToken)
    {
        var result = await connections.RevokeAsync(User.GetUserId()!, id, cancellationToken);
        if (result.IsFailure)
            SetErrorMessage(result.Error.Message);
        else
            SetStatusMessage("The app was disconnected. Its next call is refused.");

        return RedirectToAction(nameof(Index));
    }
}
