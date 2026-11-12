using System.Text.Json;
using eShopMonolith.Application.Diagnostics;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Messaging;
using eShopMonolith.Domain.Entities;
using Microsoft.Extensions.Logging;

namespace eShopMonolith.Application.Services;

/// <summary>
/// Sends due outbox messages one by one and marks each as sent or failed. A failed message does not block the others:
/// it waits longer (back-off) and is given up after <see cref="OutboxMessage.MaxAttempts"/>.
/// <para>
/// <b>Claim first.</b> The messages of a round are claimed for <see cref="Lease"/> before anything is sent, so a second
/// app instance (scale-out, or the old and the new instance during a restart) skips them instead of sending the same
/// e-mail again. If this process dies, the lease runs out and the messages are due again – nothing gets stuck.
/// </para>
/// <para>
/// <b>Saved after each message.</b> Delivery is still at-least-once: if the process stops between "sent" and "saved as
/// sent", that one e-mail is sent again – but only that one, not the rest of the round.
/// </para>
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
    ShopMetrics metrics,
    ILogger<OutboxProcessor> logger) : IOutboxProcessor
{
    public const int BatchSize = 20;

    /// <summary>How many finished messages one delete statement removes, so it never holds many locks at once.</summary>
    public const int DeleteBatchSize = 500;

    /// <summary>
    /// How long a claimed message belongs to this processor. Far longer than a round needs (20 e-mails, each sent and
    /// saved in about a second), short enough that a crashed instance's messages go out again a few minutes later.
    /// </summary>
    public static readonly TimeSpan Lease = TimeSpan.FromMinutes(2);

    public async Task<int> ProcessDueAsync(CancellationToken cancellationToken = default)
    {
        // The claim runs every few seconds and usually finds nothing: it gets no span of its own (the host drops such
        // parentless database spans), otherwise the traces would be mostly empty polling.
        var due = await outbox.ClaimDueAsync(UtcNow, BatchSize, Lease, cancellationToken);
        if (due.Count == 0)
            return 0;

        // Background work has no HTTP request: without this span the e-mails would be invisible in the traces.
        using var batch = ShopTelemetry.ActivitySource.StartActivity("Outbox.ProcessDue");
        batch?.SetTag(ShopTelemetry.Tags.BatchSize, due.Count);

        foreach (var message in due)
        {
            using var send = ShopTelemetry.ActivitySource.StartActivity("Outbox.Send");
            send?.SetTag(ShopTelemetry.Tags.MessageId, message.Id);
            send?.SetTag(ShopTelemetry.Tags.MessageType, message.Type);

            try
            {
                await emailSender.SendAsync(Compose(message), cancellationToken);
                message.MarkSent(UtcNow);
                Handled(send, ShopMetrics.OutboxOutcomes.Sent);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                message.MarkFailed($"{ex.GetType().Name}: {ex.Message}", UtcNow);
                send?.AddException(ex);
                // Only ids and types: the payload contains personal data.
                if (message.FailedAtUtc is null)
                {
                    LogSendFailed(ex, message.Id, message.Type, message.Attempts);
                    Handled(send, ShopMetrics.OutboxOutcomes.Retry);
                }
                else
                {
                    LogGivenUp(ex, message.Id, message.Type, message.Attempts);
                    Handled(send, ShopMetrics.OutboxOutcomes.GivenUp);
                }

                send.RecordFailure(ex.GetType().Name);
            }

            // After each message, with CancellationToken.None: what was sent must be recorded, even while the app is
            // shutting down. A failed save leaves the message claimed; it is sent again when the lease runs out.
            var saved = await unitOfWork.SaveChangesAsync(CancellationToken.None);
            if (saved.IsFailure)
            {
                LogSaveFailed(saved.Error.Code, message.Id);
                send.RecordFailure(saved.Error.Code);
            }
        }

        return due.Count;
    }

    public async Task<int> DeleteFinishedAsync(TimeSpan sentRetention, TimeSpan failedRetention, CancellationToken cancellationToken = default)
    {
        var now = UtcNow;
        var total = 0;
        int deleted;
        do
        {
            deleted = await outbox.DeleteFinishedAsync(now - sentRetention, now - failedRetention, DeleteBatchSize, cancellationToken);
            total += deleted;
        }
        while (deleted == DeleteBatchSize);

        if (total > 0)
            LogDeleted(total);

        return total;
    }

    private DateTime UtcNow => timeProvider.GetUtcNow().UtcDateTime;

    private void Handled(System.Diagnostics.Activity? send, string outcome)
    {
        send?.SetTag(ShopTelemetry.Tags.Outcome, outcome);
        metrics.OutboxMessageHandled(outcome);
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

    [LoggerMessage(Level = LogLevel.Error, Message = "Outbox state of message {MessageId} could not be saved ({ErrorCode}); it may be sent again.")]
    private partial void LogSaveFailed(string errorCode, Guid messageId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Deleted {Count} finished outbox messages past their retention.")]
    private partial void LogDeleted(int count);
}
