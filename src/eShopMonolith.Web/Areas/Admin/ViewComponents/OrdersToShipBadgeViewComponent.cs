using eShopMonolith.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace eShopMonolith.Web.Areas.Admin.ViewComponents;

/// <summary>The number of placed orders waiting to be shipped, next to "Orders" in the admin sidebar.</summary>
public sealed class OrdersToShipBadgeViewComponent(IOrderAdminService orderService) : ViewComponent
{
    public async Task<IViewComponentResult> InvokeAsync() =>
        View(await orderService.CountPlacedAsync(HttpContext.RequestAborted));
}
