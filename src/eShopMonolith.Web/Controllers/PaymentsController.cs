using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Constants;
using eShopMonolith.Domain.Enums;
using eShopMonolith.Web.Extensions;
using eShopMonolith.Web.Models.Payments;
using eShopMonolith.Web.Options;
using eShopMonolith.Web.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace eShopMonolith.Web.Controllers;

/// <summary>To the payment provider's site and back, or by card on a page of the shop.</summary>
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

    /// <summary>A page of its own, with nothing else on it: the provider's script runs here (ADR 0020).</summary>
    [HttpGet]
    public async Task<IActionResult> Card(Guid id, CancellationToken cancellationToken)
    {
        var found = await orderService.GetMyOrderAsync(UserId, id, cancellationToken);
        if (found.IsFailure)
            return NotFound();

        var order = found.Value;
        if (order.Payment?.Channel != PaymentChannel.Card || !paymentService.CanContinue(order) || paymentService.CardFields is not { } fields)
            return RedirectToOrder(id);

        HttpContext.AllowEmbeddedSite(fields.Script);
        return View(new CardPaymentViewModel
        {
            OrderId = id, OrderNumber = order.Number, Total = order.Total, Provider = paymentService.Provider, Fields = fields,
        });
    }

    /// <summary>For the page's script, right before it sends the card to the provider.</summary>
    [HttpPost]
    [EnableRateLimiting(RateLimitPolicies.Orders)]
    public async Task<IActionResult> StartCard(Guid id, CancellationToken cancellationToken)
    {
        // As in Pay: a card confirmed before the browser was closed only waits to be charged.
        var paid = await paymentService.ConfirmAsync(UserId, id, cancellationToken);
        if (paid.IsSuccess || (paid.Error != PaymentErrors.NotPaid && paid.Error != PaymentErrors.CardDeclined))
            return CardAnswer(id, paid);

        var started = await paymentService.StartCardAsync(UserId, id, this.PaymentReturnLinks(id), cancellationToken);
        return started.IsSuccess ? Json(new CardPaymentAnswerModel(Reference: started.Value)) : CardAnswer(id, started);
    }

    /// <summary>The provider's script finished. What it said is not asked: a browser can say anything.</summary>
    [HttpPost]
    public async Task<IActionResult> ConfirmCard(Guid id, CancellationToken cancellationToken)
    {
        var paid = await paymentService.ConfirmAsync(UserId, id, cancellationToken);
        return CardAnswer(id, paid.Error == PaymentErrors.NotPaid ? Result.Failure(PaymentErrors.CardNotConfirmed) : paid);
    }

    /// <summary>A message for the card page while another try makes sense; otherwise the way to the order.</summary>
    private IActionResult CardAnswer(Guid id, Result result)
    {
        if (result.Error == OrderErrors.NotFound)
            return NotFound();
        if (result.IsFailure && CanTryAgain.Contains(result.Error))
            return Json(new CardPaymentAnswerModel(Message: result.Error.Message));

        ShowOnNextPage(result);
        return Json(new CardPaymentAnswerModel(Next: Url.Action("Details", "Orders", new { id })));
    }

    private static readonly Error[] CanTryAgain =
    [
        PaymentErrors.CardNotConfirmed, PaymentErrors.CardDeclined, PaymentErrors.ProviderUnavailable, PaymentErrors.ProviderRejected,
        CommonErrors.ConcurrencyConflict,
    ];

    private IActionResult ToOrder(Guid id, Result result)
    {
        if (result.Error == OrderErrors.NotFound)
            return NotFound();

        ShowOnNextPage(result);
        return RedirectToOrder(id);
    }

    private void ShowOnNextPage(Result result)
    {
        if (result.IsSuccess)
            TempData.SetStatusMessage("Thank you! Your payment arrived and your order is placed.");
        else if (result.Error == PaymentErrors.Pending)
            TempData.SetStatusMessage(result.Error.Message);
        else
            TempData.SetErrorMessage(result.Error.Message);
    }

    private RedirectToActionResult RedirectToOrder(Guid id) => RedirectToAction("Details", "Orders", new { id });

    // [Authorize] guarantees a signed-in user, so the id claim is always there.
    private string UserId => User.GetUserId()!;
}
