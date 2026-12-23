using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Settings;
using eShopMonolith.Domain.Constants;
using eShopMonolith.Domain.Enums;
using eShopMonolith.Web.Extensions;
using eShopMonolith.Web.Models.Orders;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace eShopMonolith.Web.Controllers;

/// <summary>The signed-in customer's own orders. The Admin area has its own OrdersController.</summary>
[Authorize(Roles = Roles.Customer)]
public sealed class OrdersController(
    IOrderService orderService, IPaymentService paymentService, PaymentSettings paymentSettings) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(int page = 1, CancellationToken cancellationToken = default) =>
        View(new MyOrdersViewModel { Orders = await orderService.GetMyOrdersAsync(UserId, page, cancellationToken) });

    [HttpGet]
    public async Task<IActionResult> Details(Guid id, CancellationToken cancellationToken)
    {
        // Someone else's order is "not found", exactly like an order that does not exist.
        var result = await orderService.GetMyOrderAsync(UserId, id, cancellationToken);
        if (result.IsFailure)
            return NotFound();

        var order = result.Value;
        // A payment started with another provider cannot be continued with this one.
        var canPay = order is { Status: OrderStatus.AwaitingPayment, Payment.Status: PaymentStatus.Started }
            && paymentService.IsAvailable && order.Payment.Provider == paymentService.Provider;
        if (canPay)
            this.AllowPaymentRedirect(paymentService);

        return View(new OrderPageViewModel
        {
            Order = order,
            CanPay = canPay,
            PayBeforeUtc = order.PlacedAtUtc + paymentSettings.HoldTime,
        });
    }

    [HttpPost]
    public async Task<IActionResult> Cancel(Guid id, CancellationToken cancellationToken)
    {
        var result = await orderService.CancelAsync(UserId, id, cancellationToken);
        if (result.Error == OrderErrors.NotFound)
            return NotFound();

        if (result.IsSuccess)
            TempData.SetStatusMessage("Your order was cancelled.");
        else if (result.Error == CommonErrors.ConcurrencyConflict)
            TempData.SetErrorMessage("Your order changed in the meantime (maybe it was just shipped). Check its status.");
        else
            TempData.SetErrorMessage(result.Error.Message);

        return RedirectToAction(nameof(Details), new { id });
    }

    // [Authorize] guarantees a signed-in user, so the id claim is always there.
    private string UserId => User.GetUserId()!;
}
