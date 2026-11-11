using eShopMonolith.Application.Requests.Shared;
using eShopMonolith.Domain.Enums;

namespace eShopMonolith.Application.Requests.Order;

/// <summary>The delivery address entered at checkout. What is bought comes from the basket, never from the request.</summary>
public sealed record CheckoutRequest(string FullName, string Street, string City, string PostalCode, string Country, string Phone);

/// <summary>Orders for the admin, newest first. <see cref="PagedRequest.Search"/> matches the order number or the recipient.</summary>
public sealed record OrderListRequest : PagedRequest
{
    /// <summary><c>null</c> = all statuses.</summary>
    public OrderStatus? Status { get; init; }

    /// <summary>Only orders placed at or after this moment (UTC, inclusive); <c>null</c> = no lower limit.</summary>
    public DateTime? PlacedFromUtc { get; init; }

    /// <summary>
    /// Only orders placed before this moment (UTC, <b>exclusive</b>); <c>null</c> = no upper limit. Exclusive, so
    /// "this week" is [Monday 00:00, next Monday 00:00) and two neighbouring ranges never count an order twice.
    /// </summary>
    public DateTime? PlacedToUtc { get; init; }
}

/// <summary>Customers for the admin, newest first. <see cref="PagedRequest.Search"/> matches the e-mail or display name.</summary>
public sealed record CustomerListRequest : PagedRequest;
