using eShopMonolith.Application.Messaging;
using eShopMonolith.Domain.Constants;

namespace eShopMonolith.Application.Services;

/// <summary>The text of the e-mail for each order event. Plain text, English.</summary>
public static class OrderEmailComposer
{
    private const string ShopName = "eShopMonolith";

    public static EmailMessage Compose(OrderEventMessage message)
    {
        var total = ShopCurrency.Format(message.Total);
        var moneyBack = $"Your payment of {total} is on its way back to you. It can take a few days to arrive.";
        var greeting = string.IsNullOrWhiteSpace(message.CustomerName) ? "Hello," : $"Hello {message.CustomerName},";

        var (subject, text) = message.Type switch
        {
            OrderEventType.Placed => (
                $"We received your order {message.OrderNumber}",
                $"Thank you for your order {message.OrderNumber}. We received it and will let you know when it ships.\n\n" +
                $"Total: {total} {(message.Paid ? "(already paid)" : "(you pay on delivery)")}."),
            OrderEventType.Shipped => (
                $"Your order {message.OrderNumber} is on its way",
                $"Your order {message.OrderNumber} has been shipped.\n\n" +
                (message.Paid
                    ? "It is already paid: there is nothing to pay on delivery."
                    : $"Please have {total} ready: you pay on delivery.")),
            OrderEventType.Cancelled => (
                $"Your order {message.OrderNumber} was cancelled",
                $"Your order {message.OrderNumber} was cancelled. " + (message.PaymentInReview
                    ? "The amount you paid does not match the order. We are looking into it and will send your money back."
                    : message.Paid ? moneyBack : "Nothing will be charged.")),
            OrderEventType.PaymentExpired => (
                $"Your order {message.OrderNumber} was cancelled",
                $"Your order {message.OrderNumber} was cancelled because it was not paid in time. Nothing was charged.\n\n" +
                "You are welcome to order again."),
            OrderEventType.PaymentReturned => (
                $"Your payment for order {message.OrderNumber} is on its way back",
                $"Your payment for order {message.OrderNumber} arrived after the order was cancelled. {moneyBack}"),
            _ => throw new ArgumentOutOfRangeException(nameof(message), message.Type, "Unknown order event type."),
        };

        return new EmailMessage(message.CustomerEmail, subject, $"{greeting}\n\n{text}\n\n{ShopName}");
    }
}
