using eShopMonolith.Application.Requests.Order;
using eShopMonolith.Application.Responses.Order;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Entities;

namespace eShopMonolith.Application.Interfaces;

/// <summary>Where to send a customer's e-mails. Personal data: <see cref="ToString"/> leaves it out.</summary>
public sealed record CustomerContact(string Email, string DisplayName)
{
    public override string ToString() => "CustomerContact";
}

/// <summary>Baskets loaded <b>with</b> their lines and products – the first real need for <c>Include</c>.</summary>
public interface IBasketRepository : IRepository<Basket>
{
    /// <summary>The customer's basket with its items and their products (tracked), or <c>null</c>.</summary>
    Task<Basket?> GetForCustomerAsync(string userId, CancellationToken cancellationToken = default);
}

/// <summary>Orders loaded with their lines and products, plus the readable order number.</summary>
public interface IOrderRepository : IRepository<Order>
{
    /// <summary>The order with its customer, lines and the lines' products (tracked), or <c>null</c>.</summary>
    Task<Order?> GetWithLinesAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>The next readable order number, e.g. "2026-001042" (from a SQL sequence).</summary>
    Task<string> NextNumberAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Customers together with their Identity account (e-mail, lock-out). Implemented in Infrastructure, because it needs
/// the Identity tables – but it is one query over one database, not a merge of modules.
/// </summary>
public interface ICustomerDirectory
{
    Task<PagedResult<CustomerSummaryResponse>> GetPagedAsync(CustomerListRequest request, CancellationToken cancellationToken = default);

    Task<CustomerSummaryResponse?> GetAsync(string userId, CancellationToken cancellationToken = default);

    Task<int> CountAsync(CancellationToken cancellationToken = default);

    /// <summary>The e-mail address and display name of a customer (by the <c>Customer</c> id), or <c>null</c>.</summary>
    Task<CustomerContact?> GetContactAsync(Guid customerId, CancellationToken cancellationToken = default);

    /// <summary>Blocks (cannot log in, current sessions end) or unblocks a customer. Never an admin.</summary>
    Task<Result> SetBlockedAsync(string userId, bool blocked, CancellationToken cancellationToken = default);
}

/// <summary>The signed-in customer's basket. <c>userId</c> is the Identity user.</summary>
public interface IBasketService
{
    /// <summary>The basket with current names, prices and stock; lines that block checkout carry a problem.</summary>
    Task<BasketResponse> GetAsync(string userId, CancellationToken cancellationToken = default);

    Task<int> GetItemCountAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>Adds units of an active product, as long as the basket does not ask for more than is in stock.</summary>
    Task<Result> AddAsync(string userId, Guid productId, int quantity, CancellationToken cancellationToken = default);

    Task<Result> ChangeQuantityAsync(string userId, Guid productId, int quantity, CancellationToken cancellationToken = default);

    Task<Result> RemoveAsync(string userId, Guid productId, CancellationToken cancellationToken = default);
}

/// <summary>Turns the customer's basket into an order.</summary>
public interface ICheckoutService
{
    /// <summary>
    /// Takes the stock, places the order with the current prices and empties the basket – <b>one transaction</b>.
    /// Returns the new order's id. If it fails, nothing is changed.
    /// </summary>
    Task<Result<Guid>> PlaceOrderAsync(string userId, CheckoutRequest request, CancellationToken cancellationToken = default);
}

/// <summary>The signed-in customer's own orders. Other customers' orders are "not found".</summary>
public interface IOrderService
{
    Task<PagedResult<OrderSummaryResponse>> GetMyOrdersAsync(string userId, int page, CancellationToken cancellationToken = default);

    Task<Result<OrderDetailsResponse>> GetMyOrderAsync(string userId, Guid orderId, CancellationToken cancellationToken = default);

    /// <summary>Cancels a placed order and gives its stock back (one transaction).</summary>
    Task<Result> CancelAsync(string userId, Guid orderId, CancellationToken cancellationToken = default);
}

/// <summary>All orders, for the admin.</summary>
public interface IOrderAdminService
{
    Task<PagedResult<OrderSummaryResponse>> GetPagedAsync(OrderListRequest request, CancellationToken cancellationToken = default);

    Task<Result<OrderDetailsResponse>> GetAsync(Guid orderId, CancellationToken cancellationToken = default);

    Task<Result> ShipAsync(Guid orderId, CancellationToken cancellationToken = default);

    Task<Result> DeliverAsync(Guid orderId, CancellationToken cancellationToken = default);

    /// <summary>Cancels a placed order and gives its stock back (one transaction).</summary>
    Task<Result> CancelAsync(Guid orderId, CancellationToken cancellationToken = default);

    /// <summary>Orders waiting to be shipped.</summary>
    Task<int> CountPlacedAsync(CancellationToken cancellationToken = default);
}

/// <summary>The admin's view of customers: account, orders and reviews.</summary>
public interface ICustomerAdminService
{
    Task<PagedResult<CustomerSummaryResponse>> GetPagedAsync(CustomerListRequest request, CancellationToken cancellationToken = default);

    Task<Result<CustomerDetailsResponse>> GetAsync(string userId, CancellationToken cancellationToken = default);

    Task<Result> BlockAsync(string userId, CancellationToken cancellationToken = default);

    Task<Result> UnblockAsync(string userId, CancellationToken cancellationToken = default);

    Task<int> CountAsync(CancellationToken cancellationToken = default);
}
