using System.ComponentModel;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Order;
using eShopMonolith.Domain.Enums;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace eShopMonolith.Web.Mcp.Tools;

/// <summary>
/// Orders for the MCP client. Shipping and cancelling go through <see cref="IOrderAdminService"/>, so the customer's
/// e-mail is written to the outbox in the same transaction as the new status – exactly as from the admin page.
/// </summary>
[McpServerToolType]
public sealed class OrderTools(IOrderAdminService orderService)
{
    [McpServerTool(Name = "ListOrders", Title = "List orders", ReadOnly = true, OpenWorld = false)]
    [Description("Lists orders, newest first, with id, order number, placedAtUtc, status, total in USD and number of items. "
        + "The result's totalCount is the number of ALL orders that match the filters (not only this page), so "
        + "\"how many orders this week\" needs one call with placedFrom/placedTo and pageSize=1.")]
    public async Task<CallToolResult> ListOrdersAsync(
        [Description("Optional: only orders in this status. AwaitingPayment = ordered but not paid online yet: it cannot be shipped, and is cancelled by itself when the payment does not come.")] OrderStatus? status = null,
        [Description("Optional: only orders placed at or after this moment. ISO 8601 WITH a UTC offset, e.g. 2026-11-09T00:00:00+01:00.")] DateTimeOffset? placedFrom = null,
        [Description("Optional: only orders placed BEFORE this moment (exclusive). ISO 8601 with a UTC offset.")] DateTimeOffset? placedTo = null,
        [Description("Optional text the order number or the recipient's name must contain.")] string? search = null,
        [Description("Page number, starting at 1.")] int page = 1,
        [Description("Orders per page, 1-100.")] int pageSize = ToolDefaults.PageSize,
        CancellationToken cancellationToken = default)
    {
        var request = new OrderListRequest
        {
            Status = status,
            PlacedFromUtc = placedFrom?.UtcDateTime,
            PlacedToUtc = placedTo?.UtcDateTime,
            Search = search,
            Page = page,
            PageSize = pageSize,
        };
        return ToolResults.Ok(await orderService.GetPagedAsync(request, cancellationToken));
    }

    [McpServerTool(Name = "GetOrder", Title = "Get order", ReadOnly = true, OpenWorld = false)]
    [Description("Returns one order with its delivery address and its lines (product, quantity, price paid, discount), "
        + "and how it is paid: paymentMethod OnDelivery, or Online with the payment's provider, status and transaction id. "
        + "Payment status NeedsReview: the provider took another amount than the order's, and the admin must solve it there by hand. "
        + "Amounts are in USD.")]
    public async Task<CallToolResult> GetOrderAsync(
        [Description("The order's id (a GUID) as returned by ListOrders - not the order number.")] Guid orderId,
        CancellationToken cancellationToken = default) =>
        ToolResults.From(await orderService.GetAsync(orderId, cancellationToken));

    [McpServerTool(Name = "MarkOrderShipped", Title = "Mark order as shipped", Destructive = true, OpenWorld = false)]
    [Description("Marks a Placed order as Shipped. The customer gets an e-mail that cannot be taken back, and the "
        + "order can no longer be cancelled. Only an order in status Placed can be shipped.")]
    public async Task<CallToolResult> MarkOrderShippedAsync(
        [Description("The order's id (a GUID) as returned by ListOrders - not the order number.")] Guid orderId,
        CancellationToken cancellationToken = default) =>
        ToolResults.From(
            await orderService.ShipAsync(orderId, cancellationToken),
            "The order is marked as shipped. The customer will get an e-mail.");

    [McpServerTool(Name = "CancelOrder", Title = "Cancel order", Destructive = true, OpenWorld = false)]
    [Description("Cancels an order in status Placed or AwaitingPayment and gives its stock back (not a shipped or delivered one). "
        + "This cannot be undone, the customer gets an e-mail, and an order paid online is refunded automatically - except when its payment status is NeedsReview.")]
    public async Task<CallToolResult> CancelOrderAsync(
        [Description("The order's id (a GUID) as returned by ListOrders - not the order number.")] Guid orderId,
        CancellationToken cancellationToken = default) =>
        ToolResults.From(
            await orderService.CancelAsync(orderId, cancellationToken),
            "The order was cancelled and its stock given back. The customer will get an e-mail.");
}
