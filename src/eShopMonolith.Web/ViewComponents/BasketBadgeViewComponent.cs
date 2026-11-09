using eShopMonolith.Application.Interfaces;
using eShopMonolith.Web.Extensions;
using Microsoft.AspNetCore.Mvc;

namespace eShopMonolith.Web.ViewComponents;

/// <summary>The basket link in the shop header, with the number of units in the basket.</summary>
public sealed class BasketBadgeViewComponent(IBasketService basketService) : ViewComponent
{
    public async Task<IViewComponentResult> InvokeAsync()
    {
        var userId = UserClaimsPrincipal.GetUserId();
        var count = userId is null ? 0 : await basketService.GetItemCountAsync(userId, HttpContext.RequestAborted);
        return View(count);
    }
}
