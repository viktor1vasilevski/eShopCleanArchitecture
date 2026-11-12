using eShopMonolith.Application.Responses.Order;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Web.Models.Shared;

namespace eShopMonolith.Web.Models.Orders;

public sealed class MyOrdersViewModel
{
    public required PagedResult<OrderSummaryResponse> Orders { get; init; }

    public PagerViewModel Pager => new()
    {
        Page = Orders.Page,
        TotalPages = Orders.TotalPages,
        TotalCount = Orders.TotalCount,
    };
}
