using eShopMonolith.Application.Responses.Discount;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Enums;
using eShopMonolith.Web.Models.Shared;

namespace eShopMonolith.Web.Areas.Admin.Models.Discounts;

public sealed class DiscountIndexViewModel
{
    public required PagedResult<DiscountListItemResponse> Discounts { get; init; }

    public string? Search { get; init; }
    public DiscountStatus? Status { get; init; }

    public bool HasFilters => Search is not null || Status is not null;

    public PagerViewModel Pager => new()
    {
        Page = Discounts.Page,
        TotalPages = Discounts.TotalPages,
        TotalCount = Discounts.TotalCount,
        RouteValues = new Dictionary<string, string?>
        {
            ["search"] = Search,
            ["status"] = Status?.ToString(),
        },
    };
}
