using eShopMonolith.Application.Requests.Shared;
using eShopMonolith.Domain.Enums;

namespace eShopMonolith.Application.Requests.Order;

/// <summary>Orders for the admin, newest first. <see cref="PagedRequest.Search"/> matches the order number or the recipient.</summary>
public sealed record OrderListRequest : PagedRequest
{
    /// <summary><c>null</c> = all statuses.</summary>
    public OrderStatus? Status { get; init; }
}
