using System.ComponentModel;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Product;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace eShopMonolith.Web.Mcp.Tools;

/// <summary>
/// The same use cases as the admin's product pages, plus the picture: downloaded from an allowed host and stored as
/// the shop's own copy (<see cref="IProductImageService"/>).
/// </summary>
[McpServerToolType]
public sealed class ProductTools(
    IProductService productService,
    IProductImageService imageService,
    ProductImageLinks imageLinks)
{
    [McpServerTool(Name = "ListProducts", Title = "List products", ReadOnly = true, OpenWorld = false)]
    [Description("Lists products (also hidden ones) with id, name, category name, list price, stock, whether "
        + "customers can see them, and imageUrl (the shop's copy of the picture; null = no picture yet). The price is "
        + "the catalog price in USD before discounts.")]
    public async Task<CallToolResult> ListProductsAsync(
        [Description("Optional: only products of this category. The category's id (a GUID) from ListCategories.")] Guid? categoryId = null,
        [Description("Optional text the product name must contain.")] string? search = null,
        [Description("Optional: true = only products visible to customers, false = only hidden ones.")] bool? isActive = null,
        [Description("Page number, starting at 1.")] int page = 1,
        [Description("Products per page, 1-100.")] int pageSize = ToolDefaults.PageSize,
        CancellationToken cancellationToken = default)
    {
        var request = new ProductListRequest
        {
            CategoryId = categoryId,
            Search = search,
            IsActive = isActive,
            Page = page,
            PageSize = pageSize,
        };
        return ToolResults.Ok(imageLinks.AddTo(await productService.GetPagedAsync(request, cancellationToken)));
    }

    [McpServerTool(Name = "GetProduct", Title = "Get product", ReadOnly = true, OpenWorld = false)]
    [Description("Returns one product with all its fields, its categoryId, its imageUrl (null = no picture) and the "
        + "concurrencyToken that UpdateProduct, SetProductImage and RemoveProductImage need.")]
    public Task<CallToolResult> GetProductAsync(
        [Description("The product's id (a GUID), as returned by ListProducts.")] Guid productId,
        CancellationToken cancellationToken = default) =>
        ProductResultAsync(productId, cancellationToken);

    [McpServerTool(Name = "CreateProduct", Title = "Create product", Destructive = false, OpenWorld = false)]
    [Description("Creates a product that customers can see and buy at once, and returns its productId. "
        + "It has no picture yet: add one with SetProductImage.")]
    public async Task<CallToolResult> CreateProductAsync(
        [Description("The product name, shown to customers.")] string name,
        [Description("The catalog price per unit in USD, e.g. 12.50. Greater than zero, at most 2 decimals.")] decimal price,
        [Description("Units in stock. Not negative.")] int stock,
        [Description("The id (a GUID) of the category it belongs to, from ListCategories.")] Guid categoryId,
        [Description("Optional description.")] string? description = null,
        CancellationToken cancellationToken = default)
    {
        var request = new CreateProductRequest(name ?? string.Empty, description, price, stock, categoryId);
        var result = await productService.CreateAsync(request, cancellationToken);
        return result.IsFailure
            ? ToolResults.Failed(result.Error)
            : ToolResults.Ok(new { productId = result.Value, message = "The product was created." });
    }

    [McpServerTool(Name = "UpdateProduct", Title = "Update product", Destructive = true, OpenWorld = false)]
    [Description("Replaces ALL editable fields of a product (name, description, price, stock, category). "
        + "Call GetProduct first, change only what was asked and send every other value back unchanged, together with "
        + "the concurrencyToken from that GetProduct call. If the product was changed in the meantime the update is "
        + "refused instead of overwriting the other change.")]
    public async Task<CallToolResult> UpdateProductAsync(
        [Description("The product's id (a GUID), as returned by ListProducts or GetProduct.")] Guid productId,
        [Description("The product name.")] string name,
        [Description("The catalog price per unit in USD. Greater than zero, at most 2 decimals.")] decimal price,
        [Description("Units in stock. Not negative.")] int stock,
        [Description("The id (a GUID) of the product's category.")] Guid categoryId,
        [Description("The concurrencyToken returned by GetProduct for this product.")] string concurrencyToken,
        [Description("The description; omit or null to clear it.")] string? description = null,
        CancellationToken cancellationToken = default)
    {
        var request = new UpdateProductRequest(name ?? string.Empty, description, price, stock, categoryId, concurrencyToken ?? string.Empty);
        var result = await productService.UpdateAsync(productId, request, cancellationToken);
        return ToolResults.From(result, "The product was saved.");
    }

    [McpServerTool(Name = "AddStock", Title = "Add stock", Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Adds units that arrived to a product's stock and returns the new stock. Use this, not UpdateProduct, "
        + "when something was delivered: it needs no concurrencyToken, and sales in the meantime do not matter. "
        + "Every call adds again: do not repeat it if you are not sure it worked, read the stock with GetProduct first.")]
    public async Task<CallToolResult> AddStockAsync(
        [Description("The product's id (a GUID), as returned by ListProducts or GetProduct.")] Guid productId,
        [Description("How many units to add (not the new total), 1-10000.")] int quantity,
        CancellationToken cancellationToken = default)
    {
        var result = await productService.AddStockAsync(productId, new AddStockRequest(quantity), cancellationToken);
        return result.IsFailure
            ? ToolResults.Failed(result.Error)
            : ToolResults.Done($"Added {quantity} to \"{result.Value.ProductName}\". {result.Value.Stock} in stock now.");
    }

    [McpServerTool(Name = "SetProductImage", Title = "Set product image", Destructive = true, OpenWorld = true)]
    [Description("Sets the product's picture from a URL: the shop downloads it once and keeps its own copy (nothing is "
        + "hotlinked), replacing the product's current picture if it has one. "
        + "Call GetProduct first and pass its concurrencyToken; skip products whose imageUrl is not null unless you "
        + "were asked to replace their picture. "
        + "Build the URL as https://loremflickr.com/800/600/<keywords>, with one to three short ENGLISH keywords taken "
        + "from the product's name and category, comma-separated without spaces – e.g. candle, book, stained,glass or "
        + "orthodox,icon. Only https URLs on loremflickr.com and picsum.photos (and the hosts they redirect to) are "
        + "accepted; JPEG, PNG or WebP up to 2 MB. Returns the product with its new imageId and imageUrl.")]
    public async Task<CallToolResult> SetProductImageAsync(
        [Description("The product's id (a GUID), as returned by ListProducts or GetProduct.")] Guid productId,
        [Description("The picture's https URL, e.g. https://loremflickr.com/800/600/candle.")] string imageUrl,
        [Description("The concurrencyToken returned by GetProduct for this product.")] string concurrencyToken,
        CancellationToken cancellationToken = default)
    {
        var result = await imageService.SetFromUrlAsync(productId, imageUrl ?? string.Empty, concurrencyToken ?? string.Empty, cancellationToken);
        return result.IsFailure ? ToolResults.Failed(result.Error) : await ProductResultAsync(productId, cancellationToken);
    }

    [McpServerTool(Name = "RemoveProductImage", Title = "Remove product image", Destructive = true, OpenWorld = false)]
    [Description("Removes the product's picture and deletes the shop's copy of it. Call GetProduct first and pass its "
        + "concurrencyToken. Returns the product, with imageUrl null.")]
    public async Task<CallToolResult> RemoveProductImageAsync(
        [Description("The product's id (a GUID), as returned by ListProducts or GetProduct.")] Guid productId,
        [Description("The concurrencyToken returned by GetProduct for this product.")] string concurrencyToken,
        CancellationToken cancellationToken = default)
    {
        var result = await imageService.RemoveAsync(productId, concurrencyToken ?? string.Empty, cancellationToken);
        return result.IsFailure ? ToolResults.Failed(result.Error) : await ProductResultAsync(productId, cancellationToken);
    }

    /// <summary>The product as GetProduct returns it: with its imageUrl and a fresh concurrencyToken.</summary>
    private async Task<CallToolResult> ProductResultAsync(Guid productId, CancellationToken cancellationToken)
    {
        var product = await productService.GetByIdAsync(productId, cancellationToken);
        return product.IsFailure ? ToolResults.Failed(product.Error) : ToolResults.Ok(imageLinks.AddTo(product.Value));
    }
}
