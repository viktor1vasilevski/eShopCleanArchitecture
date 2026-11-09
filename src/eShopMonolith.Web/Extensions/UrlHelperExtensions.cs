using eShopMonolith.Web.Controllers;
using Microsoft.AspNetCore.Mvc;

namespace eShopMonolith.Web.Extensions;

public static class UrlHelperExtensions
{
    /// <summary>The URL of a product's image, or <c>null</c> if the product has no image.</summary>
    public static string? ProductImage(this IUrlHelper url, Guid productId, Guid? imageId) =>
        imageId is { } id
            ? url.RouteUrl(ImagesController.ProductImageRouteName, new { area = "", productId, imageId = id })
            : null;
}
