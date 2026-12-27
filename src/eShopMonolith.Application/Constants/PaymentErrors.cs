using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Constants;

public static class PaymentErrors
{
    public static readonly Error NotAvailable = new(
        "Payment.NotAvailable", "Online payment is not available right now.");

    /// <summary>No answer: nobody knows what happened, and the next question will probably fail too.</summary>
    public static readonly Error ProviderUnavailable = new(
        "Payment.ProviderUnavailable", "The payment service does not answer right now. Please try again in a few minutes.");

    /// <summary>An answer, but not one that helps; it is about this payment only.</summary>
    public static readonly Error ProviderRejected = new(
        "Payment.ProviderRejected", "The payment service could not handle this payment. Please try again later, or cancel the order.");

    public static readonly Error NotPaid = new(
        "Payment.NotPaid", "The payment was not finished, so nothing was charged. You can pay now or cancel the order.");

    /// <summary>Also when the customer closed the bank's window.</summary>
    public static readonly Error CardNotConfirmed = new(
        "Payment.CardNotConfirmed", "The card was not confirmed, so nothing was charged. You can try again or use another card.");

    public static readonly Error CardDeclined = new(
        "Payment.CardDeclined", "Your bank declined the card, so nothing was charged. You can try another card.");

    public static readonly Error TooManyDeclinedCards = new(
        "Payment.TooManyDeclinedCards",
        "Too many cards were declined for this order, so nothing was charged. Please cancel it and choose another way to pay.");

    /// <summary>Not reachable through the pages: each order leads to its own way.</summary>
    public static readonly Error OtherWayToPay = new(
        "Payment.OtherWayToPay", "This order is paid another way. Open the order and choose \"Pay now\".");

    public static readonly Error Pending = new(
        "Payment.Pending", "The payment service is still checking your payment. We will send you an e-mail when it arrives.");

    public static readonly Error AlreadyPaid = new("Payment.AlreadyPaid", "This order is already paid.");

    public static readonly Error OrderCancelled = new(
        "Payment.OrderCancelled", "This order was cancelled. If you were charged, the money is on its way back to you.");

    public static readonly Error AmountMismatch = new(
        "Payment.AmountMismatch", "The amount paid does not match the order. We are looking into it.");

    /// <summary>For the caller of the webhook, not for a customer.</summary>
    public static readonly Error NotificationNotGenuine = new(
        "Payment.NotificationNotGenuine", "The message was not sent by the payment service.");
}
