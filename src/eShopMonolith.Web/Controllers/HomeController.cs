using System.Diagnostics;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Catalog;
using eShopMonolith.Domain.Exceptions;
using eShopMonolith.Web.Models;
using eShopMonolith.Web.Models.Catalog;
using Microsoft.AspNetCore.Diagnostics;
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

    /// <summary>
    /// Rendered by the exception handler middleware after <c>GlobalExceptionHandler</c> has logged the exception and
    /// set the status code. No HTTP method attribute and no anti-forgery check: the failed request is re-executed here
    /// with its original method (a failed POST stays a POST).
    /// </summary>
    [IgnoreAntiforgeryToken]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        var exception = HttpContext.Features.Get<IExceptionHandlerFeature>()?.Error;
        var traceId = Activity.Current?.TraceId.ToString() ?? HttpContext.TraceIdentifier;

        return View(exception is DomainException domainException
            ? new ErrorViewModel
            {
                StatusCode = Response.StatusCode,
                Title = "This could not be done",
                Message = domainException.Message,
                TraceId = traceId,
            }
            : new ErrorViewModel
            {
                StatusCode = Response.StatusCode,
                Title = "Something went wrong",
                Message = "An unexpected error occurred while processing your request. Please try again.",
                TraceId = traceId,
            });
    }

    /// <summary>Shown for 404 and other error status codes (see UseStatusCodePagesWithReExecute).</summary>
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult HttpStatus(int code)
    {
        Response.StatusCode = code;
        return View(code);
    }
}
