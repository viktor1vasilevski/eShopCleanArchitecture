using eShopMonolith.Application.Interfaces;
using eShopMonolith.Domain.Constants;
using eShopMonolith.Web.Extensions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace eShopMonolith.Web.Controllers;

/// <summary>The signed-in customer's basket.</summary>
[Authorize(Roles = Roles.Customer)]
public sealed class BasketController(IBasketService basketService) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken) =>
        View(await basketService.GetAsync(UserId, cancellationToken));

    [HttpPost]
    public async Task<IActionResult> Add(Guid productId, int quantity = 1, string? returnUrl = null, CancellationToken cancellationToken = default)
    {
        var result = await basketService.AddAsync(UserId, productId, quantity, cancellationToken);
        if (result.IsSuccess)
        {
            TempData.SetStatusMessage("Added to your basket.");
            return RedirectToAction(nameof(Index));
        }

        TempData.SetErrorMessage(result.Error.Message);
        return this.RedirectToLocal(returnUrl, () => RedirectToAction(nameof(Index)));
    }

    [HttpPost]
    public async Task<IActionResult> Update(Guid productId, int quantity, CancellationToken cancellationToken)
    {
        var result = await basketService.ChangeQuantityAsync(UserId, productId, quantity, cancellationToken);
        if (result.IsFailure)
            TempData.SetErrorMessage(result.Error.Message);

        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> Remove(Guid productId, CancellationToken cancellationToken)
    {
        var result = await basketService.RemoveAsync(UserId, productId, cancellationToken);
        if (result.IsFailure)
            TempData.SetErrorMessage(result.Error.Message);

        return RedirectToAction(nameof(Index));
    }

    // [Authorize] guarantees a signed-in user, so the id claim is always there.
    private string UserId => User.GetUserId()!;
}
