using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Order;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Enums;
using eShopMonolith.Web.Areas.Admin.Models.Orders;
using Microsoft.AspNetCore.Mvc;

namespace eShopMonolith.Web.Areas.Admin.Controllers;

/// <summary>Processing orders: Placed → Shipped → Delivered, or Cancelled before shipping.</summary>
public sealed class OrdersController(IOrderAdminService orderService) : AdminControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Index(OrderStatus? status, string? search, int page = 1, CancellationToken cancellationToken = default)
    {
        var request = new OrderListRequest { Status = status, Search = search, Page = page };
        var orders = await orderService.GetPagedAsync(request, cancellationToken);
        var placed = await orderService.CountPlacedAsync(cancellationToken);

        return View(new OrderIndexViewModel { Orders = orders, Status = status, Search = request.Search, PlacedCount = placed });
    }

    [HttpGet]
    public async Task<IActionResult> Details(Guid id, CancellationToken cancellationToken)
    {
        var result = await orderService.GetAsync(id, cancellationToken);
        return result.IsFailure ? NotFound() : View(result.Value);
    }

    [HttpPost]
    public async Task<IActionResult> Ship(Guid id, CancellationToken cancellationToken) =>
        Done(id, await orderService.ShipAsync(id, cancellationToken), "The order is marked as shipped.");

    [HttpPost]
    public async Task<IActionResult> Deliver(Guid id, CancellationToken cancellationToken) =>
        Done(id, await orderService.DeliverAsync(id, cancellationToken), "The order is marked as delivered.");

    [HttpPost]
    public async Task<IActionResult> Cancel(Guid id, CancellationToken cancellationToken) =>
        Done(id, await orderService.CancelAsync(id, cancellationToken), "The order was cancelled and its stock given back.");

    private IActionResult Done(Guid id, Result result, string successMessage)
    {
        if (result.Error == OrderErrors.NotFound)
            return NotFound();

        if (result.IsSuccess)
            SetStatusMessage(successMessage);
        else if (result.Error == CommonErrors.ConcurrencyConflict)
            SetErrorMessage("The order changed in the meantime (maybe the customer cancelled it). Check its status and try again.");
        else
            SetErrorMessage(result.Error.Message);

        return RedirectToAction(nameof(Details), new { id });
    }
}
