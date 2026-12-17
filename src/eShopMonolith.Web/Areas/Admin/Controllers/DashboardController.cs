using eShopMonolith.Application.Interfaces;
using eShopMonolith.Web.Areas.Admin.Models;
using Microsoft.AspNetCore.Mvc;

namespace eShopMonolith.Web.Areas.Admin.Controllers;

public sealed class DashboardController(
    IProductService productService,
    IReviewModerationService moderationService,
    IOrderAdminService orderService,
    ICustomerAdminService customerService,
    IShopStatisticsService statisticsService) : AdminControllerBase
{
    /// <summary>The admin's start page with the counters and charts.</summary>
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken) =>
        View(new DashboardViewModel(
            await productService.GetStatsAsync(cancellationToken),
            await moderationService.CountPendingAsync(cancellationToken),
            await orderService.CountPlacedAsync(cancellationToken),
            await customerService.CountAsync(cancellationToken),
            await statisticsService.GetAsync(cancellationToken)));
}
