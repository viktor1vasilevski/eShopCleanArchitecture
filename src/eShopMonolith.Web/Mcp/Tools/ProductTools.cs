using System.ComponentModel;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Product;
using FluentValidation;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace eShopMonolith.Web.Mcp.Tools;

/// <summary>Products for the MCP client – the same use cases as the admin's product pages. Images stay in the admin form.</summary>
[McpServerToolType]
public sealed class ProductTools(
    IProductService productService,
    IValidator<CreateProductRequest> createValidator,
    IValidator<UpdateProductRequest> updateValidator)
{
    [McpServerTool(Name = "ListProducts", Title = "List products", ReadOnly = true, OpenWorld = false)]
    [Description("Lists products (also hidden ones) with id, name, category name, list price, stock and whether "
        + "customers can see them. The price is the catalog price before discounts.")]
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
        return ToolResults.Ok(await productService.GetPagedAsync(request, cancellationToken));
    }

    [McpServerTool(Name = "GetProduct", Title = "Get product", ReadOnly = true, OpenWorld = false)]
    [Description("Returns one product with all its fields, its categoryId and the concurrencyToken that UpdateProduct needs.")]
    public async Task<CallToolResult> GetProductAsync(
        [Description("The product's id (a GUID), as returned by ListProducts.")] Guid productId,
        CancellationToken cancellationToken = default) =>
        ToolResults.From(await productService.GetByIdAsync(productId, cancellationToken));

    [McpServerTool(Name = "CreateProduct", Title = "Create product", Destructive = false, OpenWorld = false)]
    [Description("Creates a product that customers can see and buy at once, and returns its productId. "
        + "It has no image; an image is added in the admin pages.")]
    public async Task<CallToolResult> CreateProductAsync(
        [Description("The product name, shown to customers.")] string name,
        [Description("The catalog price per unit, e.g. 12.50. Greater than zero, at most 2 decimals.")] decimal price,
        [Description("Units in stock. Not negative.")] int stock,
        [Description("The id (a GUID) of the category it belongs to, from ListCategories.")] Guid categoryId,
        [Description("Optional description.")] string? description = null,
        CancellationToken cancellationToken = default)
    {
        var request = new CreateProductRequest(name ?? string.Empty, description, price, stock, categoryId);
        var validation = await createValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
            return ToolResults.Invalid(validation);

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
        [Description("The catalog price per unit. Greater than zero, at most 2 decimals.")] decimal price,
        [Description("Units in stock. Not negative.")] int stock,
        [Description("The id (a GUID) of the product's category.")] Guid categoryId,
        [Description("The concurrencyToken returned by GetProduct for this product.")] string concurrencyToken,
        [Description("The description; omit or null to clear it.")] string? description = null,
        CancellationToken cancellationToken = default)
    {
        var request = new UpdateProductRequest(name ?? string.Empty, description, price, stock, categoryId, concurrencyToken ?? string.Empty);
        var validation = await updateValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
            return ToolResults.Invalid(validation);

        var result = await productService.UpdateAsync(productId, request, cancellationToken);
        return ToolResults.From(result, "The product was saved.");
    }
}
