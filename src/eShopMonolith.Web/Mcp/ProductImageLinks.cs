using System.Text.Json;
using System.Text.Json.Nodes;
using eShopMonolith.Web.Controllers;
using eShopMonolith.Web.Options;
using Microsoft.Extensions.Options;

namespace eShopMonolith.Web.Mcp;

/// <summary>
/// Absolute picture URLs for MCP results: a path means nothing outside the shop's pages. From
/// <c>Shop:PublicBaseUrl</c>, because the request's <c>Host</c> is chosen by the client.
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
    /// Adds <c>imageUrl</c> next to <c>imageId</c>, on the object or on each of its <c>items</c>.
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
