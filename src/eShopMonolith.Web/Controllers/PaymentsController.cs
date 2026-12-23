using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Constants;
using eShopMonolith.Domain.Enums;
using eShopMonolith.Web.Extensions;
using eShopMonolith.Web.Options;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace eShopMonolith.Web.Controllers;

/// <summary>To the payment provider's site and back. Every action ends on the order page or at the provider.</summary>
[Authorize(Roles = Roles.Customer)]
public sealed class PaymentsController(IPaymentService paymentService, IOrderService orderService) : Controller
{
    [HttpPost]
    [EnableRateLimiting(RateLimitPolicies.Orders)]
    public async Task<IActionResult> Pay(Guid id, CancellationToken cancellationToken)
    {
        // The customer may have approved already and closed the browser: then there is nothing left to ask.
        var paid = await paymentService.ConfirmAsync(UserId, id, cancellationToken);
        if (paid.IsSuccess || paid.Error != PaymentErrors.NotPaid)
            return ToOrder(id, paid);

        var started = await paymentService.StartAsync(UserId, id, this.PaymentReturnLinks(id), cancellationToken);
        return started.IsSuccess ? Redirect(started.Value) : ToOrder(id, started);
    }

    /// <summary>
    /// The provider sends the customer here, so it is a GET although it takes the money. Harmless: only the customer's own
    /// order, only if they approved it at the provider, only once.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> Approved(Guid id, CancellationToken cancellationToken) =>
        ToOrder(id, await paymentService.ConfirmAsync(UserId, id, cancellationToken));

    [HttpGet]
    public async Task<IActionResult> Cancelled(Guid id, CancellationToken cancellationToken)
    {
        var order = await orderService.GetMyOrderAsync(UserId, id, cancellationToken);
        if (order.IsFailure)
            return NotFound();

        // An old link, opened after money was taken another way, must not say that nothing was charged.
        if (order.Value is { Status: OrderStatus.AwaitingPayment, Payment.Status: PaymentStatus.Started })
            TempData.SetErrorMessage(PaymentErrors.NotPaid.Message);
        return RedirectToOrder(id);
    }

    private IActionResult ToOrder(Guid id, Result result)
    {
        if (result.Error == OrderErrors.NotFound)
            return NotFound();

        if (result.IsSuccess)
            TempData.SetStatusMessage("Thank you! Your payment arrived and your order is placed.");
        else if (result.Error == PaymentErrors.Pending)
            TempData.SetStatusMessage(result.Error.Message);
        else
            TempData.SetErrorMessage(result.Error.Message);
        return RedirectToOrder(id);
    }

    private RedirectToActionResult RedirectToOrder(Guid id) => RedirectToAction("Details", "Orders", new { id });

    // [Authorize] guarantees a signed-in user, so the id claim is always there.
    private string UserId => User.GetUserId()!;
}
