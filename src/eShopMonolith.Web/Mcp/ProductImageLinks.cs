using System.Text.Json;
using System.Text.Json.Nodes;
using eShopMonolith.Web.Controllers;
using eShopMonolith.Web.Options;
using Microsoft.Extensions.Options;

namespace eShopMonolith.Web.Mcp;

/// <summary>
/// The absolute address of a product's picture for MCP results (Phase 33): the client is not a browser on the shop's
/// pages, so a path alone means nothing to it. Built from <c>Shop:PublicBaseUrl</c> (the request's <c>Host</c> is
/// chosen by the client) and the route of <see cref="ImagesController"/>. A hidden product's picture is only served to
/// a signed-in admin.
/// </summary>
public sealed class ProductImageLinks(IOptions<ShopOptions> shop, LinkGenerator links)
{
    public const string PropertyName = "imageUrl";

    public string? For(Guid productId, Guid? imageId)
    {
        if (imageId is not { } id)
            return null;

        var path = links.GetPathByName(ImagesController.ProductImageRouteName, new { productId, imageId = id })
            ?? throw new InvalidOperationException("The product image route is missing.");
        return new Uri(shop.Value.PublicBaseUrl!, path).AbsoluteUri;
    }

    /// <summary>
    /// <paramref name="value"/> as the tools return it, with <c>imageUrl</c> next to <c>imageId</c>: on the object itself,
    /// or on every element of its <c>items</c> (a paged list). The value must have <c>id</c> and <c>imageId</c>.
    /// </summary>
    public JsonObject AddTo<T>(T value)
    {
        var json = JsonSerializer.SerializeToNode(value, ToolResults.Json)!.AsObject();
        if (json["items"] is JsonArray items)
        {
            foreach (var item in items)
                Add(item!.AsObject());
        }
        else
        {
            Add(json);
        }

        return json;
    }

    private void Add(JsonObject product) =>
        product[PropertyName] = For(product["id"]!.GetValue<Guid>(), product["imageId"]?.GetValue<Guid>());
}
