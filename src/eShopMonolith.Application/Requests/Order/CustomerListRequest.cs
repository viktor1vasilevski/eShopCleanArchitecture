using eShopMonolith.Application.Requests.Shared;

namespace eShopMonolith.Application.Requests.Order;

/// <summary>Customers for the admin, newest first. <see cref="PagedRequest.Search"/> matches the e-mail or display name.</summary>
public sealed record CustomerListRequest : PagedRequest;
