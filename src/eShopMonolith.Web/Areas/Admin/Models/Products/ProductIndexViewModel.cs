using eShopMonolith.Application.Responses.Category;
using eShopMonolith.Application.Responses.Product;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Web.Models.Shared;

namespace eShopMonolith.Web.Areas.Admin.Models.Products;

public sealed class ProductIndexViewModel
{
    public required PagedResult<ProductListItemResponse> Products { get; init; }
    public required IReadOnlyList<CategoryOptionResponse> Categories { get; init; }

    public string? Search { get; init; }
    public Guid? CategoryId { get; init; }

    /// <summary><c>active</c>, <c>inactive</c> or empty for all.</summary>
    public string? Status { get; init; }

    public bool HasFilters => Search is not null || CategoryId is not null || !string.IsNullOrEmpty(Status);

    public PagerViewModel Pager => new()
    {
        Page = Products.Page,
        TotalPages = Products.TotalPages,
        TotalCount = Products.TotalCount,
        RouteValues = new Dictionary<string, string?>
        {
            ["search"] = Search,
            ["categoryId"] = CategoryId?.ToString(),
            ["status"] = Status,
        },
    };
}
