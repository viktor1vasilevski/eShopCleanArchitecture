using eShopMonolith.Application.Responses.Order;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Web.Models.Shared;

namespace eShopMonolith.Web.Areas.Admin.Models.Customers;

public sealed class CustomerIndexViewModel
{
    public required PagedResult<CustomerSummaryResponse> Customers { get; init; }
    public string? Search { get; init; }

    public PagerViewModel Pager => new()
    {
        Page = Customers.Page,
        TotalPages = Customers.TotalPages,
        TotalCount = Customers.TotalCount,
        RouteValues = new Dictionary<string, string?> { ["search"] = Search },
    };
}
