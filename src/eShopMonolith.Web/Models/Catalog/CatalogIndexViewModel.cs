using eShopMonolith.Application.Responses.Catalog;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Web.Models.Shared;

namespace eShopMonolith.Web.Models.Catalog;

public sealed class CatalogIndexViewModel
{
    public required PagedResult<CatalogProductResponse> Products { get; init; }
    public required IReadOnlyList<CatalogCategoryResponse> Categories { get; init; }

    public string? Search { get; init; }
    public Guid? CategoryId { get; init; }

    public CatalogCategoryResponse? SelectedCategory => Categories.FirstOrDefault(c => c.Id == CategoryId);

    public bool HasFilters => Search is not null || CategoryId is not null;

    public PagerViewModel Pager => new()
    {
        Page = Products.Page,
        TotalPages = Products.TotalPages,
        TotalCount = Products.TotalCount,
        RouteValues = new Dictionary<string, string?>
        {
            ["search"] = Search,
            ["categoryId"] = CategoryId?.ToString(),
        },
    };
}
