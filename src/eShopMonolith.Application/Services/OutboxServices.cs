using System.Globalization;
using System.Text.Json;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Messaging;
using eShopMonolith.Domain.Entities;
using Microsoft.Extensions.Logging;

namespace eShopMonolith.Application.Services;

/// <summary>
/// Turns "something happened to an order" into an outbox message. The caller saves it with the order change (same unit
/// of work): an order is never saved without its e-mail, and no e-mail exists for an order that was not saved.
/// </summary>
internal sealed class OrderEventRecorder(
    IOutboxRepository outbox,
    ICustomerDirectory customers,
    TimeProvider timeProvider)
{
    public async Task RecordAsync(Order order, OrderEventType type, CancellationToken cancellationToken)
    {
        // Anonymised orders (deleted account) have no one to tell.
        if (order.CustomerId is not { } customerId)
            return;

        var contact = await customers.GetContactAsync(customerId, cancellationToken);
        if (contact is null)
            return;

        var occurredAtUtc = timeProvider.GetUtcNow().UtcDateTime;
        var message = new OrderEventMessage(
            type, order.Id, order.Number, contact.Email, contact.DisplayName, order.Total, occurredAtUtc);

        outbox.Add(OutboxMessage.Create(OrderEventMessage.MessageType, message.Serialize(), customerId, occurredAtUtc));
    }
}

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

/// <summary>
/// Sends due outbox messages one by one and marks each as sent or failed. A failed message does not block the others:
/// it waits longer (back-off) and is given up after <see cref="OutboxMessage.MaxAttempts"/>. Delivery is at-least-once:
/// if the process stops between "sent" and "saved as sent", the e-mail is sent again.
/// <para>
/// eShopAzure: outbox → Service Bus → Azure Function → e-mail. Here the web app sends the e-mail itself – the outbox
/// alone already gives the guarantee that matters (no lost e-mail, no e-mail for an order that does not exist).
/// </para>
/// </summary>
internal sealed partial class OutboxProcessor(
    IOutboxRepository outbox,
    IEmailSender emailSender,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    ILogger<OutboxProcessor> logger) : IOutboxProcessor
{
    public const int BatchSize = 20;

    public async Task<int> ProcessDueAsync(CancellationToken cancellationToken = default)
    {
        var due = await outbox.GetDueAsync(timeProvider.GetUtcNow().UtcDateTime, BatchSize, cancellationToken);
        if (due.Count == 0)
            return 0;

        foreach (var message in due)
        {
            try
            {
                await emailSender.SendAsync(Compose(message), cancellationToken);
                message.MarkSent(timeProvider.GetUtcNow().UtcDateTime);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                message.MarkFailed($"{ex.GetType().Name}: {ex.Message}", timeProvider.GetUtcNow().UtcDateTime);
                // Only ids and types: the payload contains personal data.
                if (message.FailedAtUtc is null)
                    LogSendFailed(ex, message.Id, message.Type, message.Attempts);
                else
                    LogGivenUp(ex, message.Id, message.Type, message.Attempts);
            }
        }

        // CancellationToken.None: what was sent must be recorded, even while the app is shutting down.
        var saved = await unitOfWork.SaveChangesAsync(CancellationToken.None);
        if (saved.IsFailure)
            LogSaveFailed(saved.Error.Code);

        return due.Count;
    }

    private static EmailMessage Compose(OutboxMessage message) => message.Type switch
    {
        OrderEventMessage.MessageType => OrderEmailComposer.Compose(OrderEventMessage.Deserialize(message.Payload)),
        _ => throw new JsonException($"Unknown outbox message type '{message.Type}'."),
    };

    [LoggerMessage(Level = LogLevel.Warning, Message = "Outbox message {MessageId} ({Type}) could not be sent (attempt {Attempts}); it will be retried.")]
    private partial void LogSendFailed(Exception exception, Guid messageId, string type, int attempts);

    [LoggerMessage(Level = LogLevel.Error, Message = "Outbox message {MessageId} ({Type}) failed {Attempts} times and is given up.")]
    private partial void LogGivenUp(Exception exception, Guid messageId, string type, int attempts);

    [LoggerMessage(Level = LogLevel.Error, Message = "Outbox state could not be saved ({ErrorCode}); sent messages may be sent again.")]
    private partial void LogSaveFailed(string errorCode);
}
