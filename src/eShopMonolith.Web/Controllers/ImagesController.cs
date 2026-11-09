using eShopMonolith.Application.Interfaces;
using eShopMonolith.Domain.Constants;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace eShopMonolith.Web.Controllers;

/// <summary>
/// Serves product images from the private blob container. The URL contains the image id, and a new upload
/// gets a new id, so a URL always means the same bytes and browsers may cache it for a year.
/// </summary>
[Route("images")]
public sealed class ImagesController(IProductImageService imageService) : Controller
{
    public const string ProductImageRouteName = "ProductImage";

    [HttpGet("products/{productId:guid}/{imageId:guid}", Name = ProductImageRouteName)]
    public async Task<IActionResult> Product(Guid productId, Guid imageId, CancellationToken cancellationToken)
    {
        // An image request should get a plain 404, not the HTML error page.
        if (HttpContext.Features.Get<IStatusCodePagesFeature>() is { } statusCodePages)
            statusCodePages.Enabled = false;

        // Customers only see images of visible products; the admin also sees hidden ones (in the admin pages).
        var isAdmin = User.IsInRole(Roles.Admin);
        var result = await imageService.GetAsync(productId, imageId, includeHidden: isAdmin, cancellationToken);
        if (result.IsFailure)
            return NotFound();

        var image = result.Value;
        Response.Headers[HeaderNames.XContentTypeOptions] = "nosniff";
        Response.Headers[HeaderNames.CacheControl] = isAdmin
            // May be a hidden product: do not let shared caches keep it.
            ? "private, max-age=3600"
            : "public, max-age=31536000, immutable";

        return File(image.Content, image.ContentType);
    }
}
