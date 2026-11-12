using System.Globalization;
using eShopMonolith.Application.Messaging;

namespace eShopMonolith.Application.Services;

/// <summary>The text of the e-mail for each order event. Plain text, English, the shop's number format (en-US).</summary>
public static class OrderEmailComposer
{
    private const string ShopName = "eShopMonolith";
    private static readonly CultureInfo ShopCulture = CultureInfo.GetCultureInfo("en-US");

    public static EmailMessage Compose(OrderEventMessage message)
    {
        var total = message.Total.ToString("N2", ShopCulture);
        var greeting = string.IsNullOrWhiteSpace(message.CustomerName) ? "Hello," : $"Hello {message.CustomerName},";

        var (subject, text) = message.Type switch
        {
            OrderEventType.Placed => (
                $"We received your order {message.OrderNumber}",
                $"Thank you for your order {message.OrderNumber}. We received it and will let you know when it ships.\n\n" +
                $"Total: {total} (you pay on delivery)."),
            OrderEventType.Shipped => (
                $"Your order {message.OrderNumber} is on its way",
                $"Your order {message.OrderNumber} has been shipped.\n\n" +
                $"Please have {total} ready: you pay on delivery."),
            OrderEventType.Cancelled => (
                $"Your order {message.OrderNumber} was cancelled",
                $"Your order {message.OrderNumber} was cancelled. Nothing will be charged."),
            _ => throw new ArgumentOutOfRangeException(nameof(message), message.Type, "Unknown order event type."),
        };

        return new EmailMessage(message.CustomerEmail, subject, $"{greeting}\n\n{text}\n\n{ShopName}");
    }
}
