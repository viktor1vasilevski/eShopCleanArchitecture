using eShopMonolith.Application.Interfaces;
using eShopMonolith.Web.Areas.Admin.Models;
using Microsoft.AspNetCore.Mvc;

namespace eShopMonolith.Web.Areas.Admin.Controllers;

public sealed class DashboardController(
    IProductService productService,
    IReviewModerationService moderationService) : AdminControllerBase
{
    /// <summary>The admin's start page with the counters. More counters arrive with their phases.</summary>
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken) =>
        View(new DashboardViewModel(
            await productService.GetStatsAsync(cancellationToken),
            await moderationService.CountPendingAsync(cancellationToken)));
}
