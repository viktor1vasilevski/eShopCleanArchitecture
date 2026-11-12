using eShopMonolith.Application.Responses.Category;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Web.Models.Shared;

namespace eShopMonolith.Web.Areas.Admin.Models.Categories;

public sealed class CategoryIndexViewModel
{
    public required PagedResult<CategoryListItemResponse> Categories { get; init; }
    public string? Search { get; init; }

    public PagerViewModel Pager => new()
    {
        Page = Categories.Page,
        TotalPages = Categories.TotalPages,
        TotalCount = Categories.TotalCount,
        RouteValues = new Dictionary<string, string?> { ["search"] = Search },
    };
}
