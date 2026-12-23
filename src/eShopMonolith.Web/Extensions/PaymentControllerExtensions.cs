using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Payment;
using eShopMonolith.Web.Security;
using Microsoft.AspNetCore.Mvc;

namespace eShopMonolith.Web.Extensions;

public static class PaymentControllerExtensions
{
    /// <summary>
    /// The address the customer uses right now, not <c>Shop:PublicBaseUrl</c>: on another address they would come back
    /// signed out. Unlike a link in an e-mail, only the person who sent the request follows it.
    /// </summary>
    public static PaymentReturnLinks PaymentReturnLinks(this Controller controller, Guid orderId)
    {
        return new PaymentReturnLinks(Link("Approved"), Link("Cancelled"));

        Uri Link(string action) => new(controller.Url.Action(action, "Payments", new { id = orderId }, controller.Request.Scheme)!);
    }

    /// <summary>For a page with a form that ends at the provider: Chrome applies the CSP to the redirect too.</summary>
    public static void AllowPaymentRedirect(this Controller controller, IPaymentService payments)
    {
        if (payments.PageOrigin is { } origin)
            controller.HttpContext.AllowFormTarget(origin);
    }
}
