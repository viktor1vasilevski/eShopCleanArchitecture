using eShopMonolith.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace eShopMonolith.Web.Controllers;

/// <summary>Public product pages. The Admin area has its own ProductsController for management.</summary>
public sealed class ProductsController(ICatalogService catalogService) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Details(Guid id, CancellationToken cancellationToken)
    {
        // Hidden products return 404, exactly like products that do not exist.
        var product = await catalogService.GetProductAsync(id, cancellationToken);
        return product.IsFailure ? NotFound() : View(product.Value);
    }
}
