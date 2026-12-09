using eShopMonolith.Application.Requests.Shared;
using eShopMonolith.Domain.Enums;

namespace eShopMonolith.Application.Requests.Order;

/// <summary>Newest first. <see cref="PagedRequest.Search"/> matches the order number or the recipient.</summary>
public sealed record OrderListRequest : PagedRequest
{
    /// <summary><c>null</c> = all statuses.</summary>
    public OrderStatus? Status { get; init; }

    /// <summary>Inclusive.</summary>
    public DateTime? PlacedFromUtc { get; init; }

    /// <summary><b>Exclusive</b>, so two neighbouring ranges never count an order twice.</summary>
    public DateTime? PlacedToUtc { get; init; }
}
