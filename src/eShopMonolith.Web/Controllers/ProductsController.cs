using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Review;
using eShopMonolith.Web.Extensions;
using eShopMonolith.Web.Models.Catalog;
using Microsoft.AspNetCore.Mvc;

namespace eShopMonolith.Web.Controllers;

/// <summary>Public product pages. The Admin area has its own ProductsController for management.</summary>
public sealed class ProductsController(
    ICatalogService catalogService,
    IReviewQueryService reviewQueryService,
    IReviewService reviewService) : Controller
{
    /// <summary>The product (with its rating, one query) and a page of approved reviews. <paramref name="page"/> pages the reviews.</summary>
    [HttpGet]
    public async Task<IActionResult> Details(Guid id, int page = 1, CancellationToken cancellationToken = default)
    {
        // Hidden products return 404, exactly like products that do not exist.
        var product = await catalogService.GetProductAsync(id, cancellationToken);
        if (product.IsFailure)
            return NotFound();

        var reviews = await reviewQueryService.GetApprovedAsync(new ProductReviewListRequest { ProductId = id, Page = page }, cancellationToken);

        var isCustomer = User.IsCustomer();
        var myReview = isCustomer && User.GetUserId() is { } userId
            ? await reviewService.GetMyReviewAsync(userId, id, cancellationToken)
            : null;

        return View(new ProductDetailsViewModel
        {
            Product = product.Value,
            Reviews = reviews,
            MyReview = myReview,
            IsCustomer = isCustomer,
            IsSignedIn = User.Identity?.IsAuthenticated == true,
        });
    }
}
