using eShopMonolith.Application.Interfaces;
using eShopMonolith.Web.Areas.Admin.Models;
using Microsoft.AspNetCore.Mvc;

namespace eShopMonolith.Web.Areas.Admin.Controllers;

public sealed class DashboardController(IProductService productService) : AdminControllerBase
{
    /// <summary>The admin's start page with the catalog counters. More counters arrive with their phases.</summary>
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken) =>
        View(new DashboardViewModel(await productService.GetStatsAsync(cancellationToken)));
}
