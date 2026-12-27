using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Catalog;
using eShopMonolith.Web.Models.Catalog;
using eShopMonolith.Web.Options;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace eShopMonolith.Web.Controllers;

public sealed class HomeController(ICatalogService catalogService) : Controller
{
    /// <summary>A grid fits 1, 2, 3 or 4 columns, so a multiple of 12 always fills whole rows.</summary>
    public const int ProductsPerPage = 12;

    [HttpGet]
    [EnableRateLimiting(RateLimitPolicies.Search)]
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
            SearchesByMeaning = catalogService.SearchesByMeaning,
        });
    }

    [HttpGet]
    public IActionResult Privacy() => View();

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult HttpStatus(int code)
    {
        // Called directly, "?code=500" would let anyone produce 500s in the logs: only the middleware chooses the code.
        if (HttpContext.Features.Get<IStatusCodeReExecuteFeature>() is null)
            code = StatusCodes.Status404NotFound;

        Response.StatusCode = code;
        return View(code);
    }
}
