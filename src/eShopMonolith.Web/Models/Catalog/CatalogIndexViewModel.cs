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

    /// <summary>The search box invites a description only when the search understands one.</summary>
    public bool SearchesByMeaning { get; init; }

    public string SearchPlaceholder => SearchesByMeaning ? "Search by name or describe what you need" : "Search products";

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
