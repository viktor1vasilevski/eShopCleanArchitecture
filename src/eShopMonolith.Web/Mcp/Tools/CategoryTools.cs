using System.ComponentModel;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Category;
using FluentValidation;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace eShopMonolith.Web.Mcp.Tools;

/// <summary>
/// Categories for the MCP client. Like <c>Areas/Admin/CategoriesController</c>: build the request, validate it, call
/// one use case, map the <c>Result</c> – no rules of its own.
/// </summary>
[McpServerToolType]
public sealed class CategoryTools(
    ICategoryService categoryService,
    IValidator<CreateCategoryRequest> createValidator,
    IValidator<UpdateCategoryRequest> updateValidator)
{
    [McpServerTool(Name = "ListCategories", Title = "List categories", ReadOnly = true, OpenWorld = false)]
    [Description("Lists the shop's product categories with their id, name, description and number of products. "
        + "Use it to find the categoryId that other tools need.")]
    public async Task<CallToolResult> ListCategoriesAsync(
        [Description("Optional text the category name must contain.")] string? search = null,
        [Description("Page number, starting at 1.")] int page = 1,
        [Description("Categories per page, 1-100.")] int pageSize = ToolDefaults.PageSize,
        CancellationToken cancellationToken = default)
    {
        var request = new CategoryListRequest { Search = search, Page = page, PageSize = pageSize };
        return ToolResults.Ok(await categoryService.GetPagedAsync(request, cancellationToken));
    }

    [McpServerTool(Name = "CreateCategory", Title = "Create category", Destructive = false, OpenWorld = false)]
    [Description("Creates a new, empty product category and returns its categoryId. Fails if the name is already used.")]
    public async Task<CallToolResult> CreateCategoryAsync(
        [Description("The category name, shown to customers. Must be unique.")] string name,
        [Description("Optional description.")] string? description = null,
        CancellationToken cancellationToken = default)
    {
        var request = new CreateCategoryRequest(name ?? string.Empty, description);
        var validation = await createValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
            return ToolResults.Invalid(validation);

        var result = await categoryService.CreateAsync(request, cancellationToken);
        return result.IsFailure
            ? ToolResults.Failed(result.Error)
            : ToolResults.Ok(new { categoryId = result.Value, message = "The category was created." });
    }

    [McpServerTool(Name = "UpdateCategory", Title = "Update category", Destructive = true, Idempotent = true, OpenWorld = false)]
    [Description("Renames a category and replaces its description. Both values are overwritten: to keep the current "
        + "description, send it again (ListCategories returns it). Customers see the change at once.")]
    public async Task<CallToolResult> UpdateCategoryAsync(
        [Description("The category's id (a GUID), as returned by ListCategories.")] Guid categoryId,
        [Description("The new name. Must be unique.")] string name,
        [Description("The new description; omit or null to clear it.")] string? description = null,
        CancellationToken cancellationToken = default)
    {
        var request = new UpdateCategoryRequest(name ?? string.Empty, description);
        var validation = await updateValidator.ValidateAsync(request, cancellationToken);
        if (!validation.IsValid)
            return ToolResults.Invalid(validation);

        var result = await categoryService.UpdateAsync(categoryId, request, cancellationToken);
        return ToolResults.From(result, "The category was saved.");
    }
}
