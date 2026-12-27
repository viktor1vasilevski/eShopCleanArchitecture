using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Order;
using eShopMonolith.Application.Responses.Order;
using eShopMonolith.Domain.Constants;
using eShopMonolith.Domain.Enums;
using eShopMonolith.Web.Extensions;
using eShopMonolith.Web.Models.Orders;
using eShopMonolith.Web.Options;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace eShopMonolith.Web.Controllers;

/// <summary>Delivery address + summary, then the order is placed – and the customer sent to pay, if they chose to pay online.</summary>
[Authorize(Roles = Roles.Customer)]
public sealed class CheckoutController(
    IBasketService basketService,
    ICheckoutService checkoutService,
    IPaymentService paymentService,
    ICustomerDirectory customers) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var basket = await basketService.GetAsync(UserId, cancellationToken);
        if (!basket.CanCheckout)
            return RedirectToAction("Index", "Basket");

        // The display name is a sensible default; the customer can change it for this delivery.
        return await PageAsync(new CheckoutViewModel { FullName = User.GetDisplayName() }, basket, cancellationToken);
    }

    [HttpPost]
    [EnableRateLimiting(RateLimitPolicies.Orders)]
    public async Task<IActionResult> Index(CheckoutViewModel model, CancellationToken cancellationToken)
    {
        var request = new CheckoutRequest(
            model.FullName ?? string.Empty, model.Street ?? string.Empty, model.City ?? string.Empty,
            model.PostalCode ?? string.Empty, model.Country ?? string.Empty, model.Phone ?? string.Empty,
            model.PaymentMethod, model.PaymentChannel);

        if (ModelState.IsValid)
        {
            var result = await checkoutService.PlaceOrderAsync(UserId, request, cancellationToken);
            if (result.IsSuccess)
                return await PlacedAsync(result.Value, model, cancellationToken);

            // Stock or availability changed while the customer was on this page: show the basket again.
            if (result.Error.Code.StartsWith("Basket.", StringComparison.Ordinal))
            {
                TempData.SetErrorMessage(result.Error.Message);
                return RedirectToAction("Index", "Basket");
            }

            ModelState.AddResultError(result.Error);
        }

        return await PageAsync(model, await basketService.GetAsync(UserId, cancellationToken), cancellationToken);
    }

    private async Task<IActionResult> PlacedAsync(Guid orderId, CheckoutViewModel model, CancellationToken cancellationToken)
    {
        if (model is { PaymentMethod: PaymentMethod.Online, PaymentChannel: PaymentChannel.Card })
            return RedirectToAction("Card", "Payments", new { id = orderId });

        if (model.PaymentMethod == PaymentMethod.Online)
        {
            var started = await paymentService.StartAsync(UserId, orderId, this.PaymentReturnLinks(orderId), cancellationToken);
            if (started.IsSuccess)
                return Redirect(started.Value);

            // The order is safe and its page offers to pay again.
            TempData.SetErrorMessage(started.Error.Message);
        }
        else
        {
            TempData.SetStatusMessage("Thank you! Your order has been placed. You pay when it is delivered.");
        }

        return RedirectToAction("Details", "Orders", new { id = orderId });
    }

    private async Task<IActionResult> PageAsync(CheckoutViewModel model, BasketResponse basket, CancellationToken cancellationToken)
    {
        model.Basket = basket;
        model.EmailConfirmed = await customers.IsEmailConfirmedAsync(UserId, cancellationToken);
        model.OnlineProvider = paymentService.IsAvailable ? paymentService.Provider : null;
        this.AllowPaymentRedirect(paymentService);
        return View(nameof(Index), model);
    }

    // [Authorize] guarantees a signed-in user, so the id claim is always there.
    private string UserId => User.GetUserId()!;
}
