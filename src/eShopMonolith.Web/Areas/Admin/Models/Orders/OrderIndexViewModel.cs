using eShopMonolith.Application.Responses.Order;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Enums;
using eShopMonolith.Web.Models.Shared;

namespace eShopMonolith.Web.Areas.Admin.Models.Orders;

public sealed class OrderIndexViewModel
{
    public required PagedResult<OrderSummaryResponse> Orders { get; init; }

    /// <summary><c>null</c> = all statuses.</summary>
    public OrderStatus? Status { get; init; }

    public string? Search { get; init; }
    public int PlacedCount { get; init; }

    public PagerViewModel Pager => new()
    {
        Page = Orders.Page,
        TotalPages = Orders.TotalPages,
        TotalCount = Orders.TotalCount,
        RouteValues = new Dictionary<string, string?> { ["status"] = Status?.ToString(), ["search"] = Search },
    };
}
