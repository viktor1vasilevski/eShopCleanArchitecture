using System.Diagnostics;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Catalog;
using eShopMonolith.Web.Models;
using eShopMonolith.Web.Models.Catalog;
using Microsoft.AspNetCore.Mvc;

namespace eShopMonolith.Web.Controllers;

public sealed class HomeController(ICatalogService catalogService) : Controller
{
    /// <summary>A grid fits 1, 2, 3 or 4 columns, so a multiple of 12 always fills whole rows.</summary>
    public const int ProductsPerPage = 12;

    /// <summary>The shop's home page is the catalog: search, category filter and product grid.</summary>
    [HttpGet]
    public async Task<IActionResult> Index(string? search, Guid? categoryId, int page = 1, CancellationToken cancellationToken = default)
    {
        var request = new CatalogProductListRequest
        {
            Search = search,
            CategoryId = categoryId,
            Page = page,
            PageSize = ProductsPerPage,
        };

        var products = await catalogService.GetProductsAsync(request, cancellationToken);
        var categories = await catalogService.GetCategoriesAsync(cancellationToken);

        return View(new CatalogIndexViewModel
        {
            Products = products,
            Categories = categories,
            Search = request.Search,
            CategoryId = categoryId,
        });
    }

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
