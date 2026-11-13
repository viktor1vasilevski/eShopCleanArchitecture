using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Order;
using eShopMonolith.Domain.Constants;
using eShopMonolith.Web.Extensions;
using eShopMonolith.Web.Models.Orders;
using eShopMonolith.Web.Options;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace eShopMonolith.Web.Controllers;

/// <summary>Delivery address + summary, then the order is placed (pay on delivery).</summary>
[Authorize(Roles = Roles.Customer)]
public sealed class CheckoutController(
    IBasketService basketService,
    ICheckoutService checkoutService,
    ICustomerDirectory customers,
    IValidator<CheckoutRequest> validator) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var basket = await basketService.GetAsync(UserId, cancellationToken);
        if (!basket.CanCheckout)
            return RedirectToAction("Index", "Basket");

        // The display name is a sensible default; the customer can change it for this delivery.
        return View(new CheckoutViewModel
        {
            Basket = basket,
            FullName = User.GetDisplayName(),
            EmailConfirmed = await customers.IsEmailConfirmedAsync(UserId, cancellationToken),
        });
    }

    [HttpPost]
    [EnableRateLimiting(RateLimitPolicies.Orders)]
    public async Task<IActionResult> Index(CheckoutViewModel model, CancellationToken cancellationToken)
    {
        var request = new CheckoutRequest(
            model.FullName ?? string.Empty, model.Street ?? string.Empty, model.City ?? string.Empty,
            model.PostalCode ?? string.Empty, model.Country ?? string.Empty, model.Phone ?? string.Empty);

        ModelState.AddValidationErrors(await validator.ValidateAsync(request, cancellationToken));
        if (ModelState.IsValid)
        {
            var result = await checkoutService.PlaceOrderAsync(UserId, request, cancellationToken);
            if (result.IsSuccess)
            {
                TempData.SetStatusMessage("Thank you! Your order has been placed. You pay when it is delivered.");
                return RedirectToAction("Details", "Orders", new { id = result.Value });
            }

            // Stock or availability changed while the customer was on this page: show the basket again.
            if (result.Error.Code.StartsWith("Basket.", StringComparison.Ordinal))
            {
                TempData.SetErrorMessage(result.Error.Message);
                return RedirectToAction("Index", "Basket");
            }

            ModelState.AddResultError(result.Error);
        }

        model.Basket = await basketService.GetAsync(UserId, cancellationToken);
        model.EmailConfirmed = await customers.IsEmailConfirmedAsync(UserId, cancellationToken);
        return View(model);
    }

    // [Authorize] guarantees a signed-in user, so the id claim is always there.
    private string UserId => User.GetUserId()!;
}
