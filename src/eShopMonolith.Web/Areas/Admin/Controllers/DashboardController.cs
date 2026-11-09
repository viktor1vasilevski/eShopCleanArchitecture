using Microsoft.AspNetCore.Mvc;

namespace eShopMonolith.Web.Areas.Admin.Controllers;

public sealed class DashboardController : AdminControllerBase
{
    /// <summary>The admin's start page. The counters (products, orders...) arrive with their phases.</summary>
    [HttpGet]
    public IActionResult Index() => View();
}
