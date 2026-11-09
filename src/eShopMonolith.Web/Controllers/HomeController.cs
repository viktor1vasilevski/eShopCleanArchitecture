using System.Diagnostics;
using eShopMonolith.Web.Models;
using Microsoft.AspNetCore.Mvc;

namespace eShopMonolith.Web.Controllers;

public sealed class HomeController : Controller
{
    /// <summary>The shop's home page. The catalog arrives in Phase 2.</summary>
    [HttpGet]
    public IActionResult Index() => View();

    [HttpGet]
    public IActionResult Privacy() => View();

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error() =>
        View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });

    /// <summary>Shown for 404 and other error status codes (see UseStatusCodePagesWithReExecute).</summary>
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult HttpStatus(int code)
    {
        Response.StatusCode = code;
        return View(code);
    }
}
