using eShopMonolith.Application.Requests.Shared;
using eShopMonolith.Domain.Enums;

namespace eShopMonolith.Application.Requests.Discount;

/// <summary>Discounts for the admin, newest start first. <see cref="PagedRequest.Search"/> matches the discount name.</summary>
public sealed record DiscountListRequest : PagedRequest
{
    /// <summary><c>null</c> = any status.</summary>
    public DiscountStatus? Status { get; init; }
}
