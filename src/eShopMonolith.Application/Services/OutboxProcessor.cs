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
/// <b>Never send past the lease.</b> Each send may take at most <see cref="SendTimeout"/>, and a send starts only while
/// the lease has at least that much time left. Otherwise a slow e-mail service could keep this processor busy after
/// the lease ran out, another instance would claim the same message, and the e-mail would go out twice. A message that
/// does not fit any more stays claimed and is due again when its lease runs out.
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
    AccountEmailComposer accountEmails,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    ShopMetrics metrics,
    ILogger<OutboxProcessor> logger) : IOutboxProcessor
{
    /// <summary>
    /// Messages claimed per round: <see cref="BatchSize"/> × <see cref="DefaultSendTimeout"/> is less than
    /// <see cref="Lease"/>, so normally the whole round fits even when every send is slow.
    /// </summary>
    public const int BatchSize = 5;

    /// <summary>How many finished messages one delete statement removes, so it never holds many locks at once.</summary>
    public const int DeleteBatchSize = 500;

    /// <summary>
    /// How long a claimed message belongs to this processor. Far longer than a round normally needs (a few e-mails,
    /// each sent and saved in about a second), short enough that a crashed instance's messages go out again a few
    /// minutes later.
    /// </summary>
    public static readonly TimeSpan Lease = TimeSpan.FromMinutes(2);

    /// <summary>The longest one send may take; a send that takes longer is cancelled and counted as a failed attempt.</summary>
    public static readonly TimeSpan DefaultSendTimeout = TimeSpan.FromSeconds(30);

    /// <summary><see cref="DefaultSendTimeout"/>; shorter only in tests, which cannot wait 30 seconds.</summary>
    internal TimeSpan SendTimeout { get; init; } = DefaultSendTimeout;

    public async Task<OutboxRound> ProcessDueAsync(CancellationToken cancellationToken = default)
    {
        // A claim often finds nothing (a sweep, or a signal for a message another round already sent): it gets no span
        // of its own (the host drops such parentless database spans), otherwise the traces would be mostly empty rounds.
        var due = await outbox.ClaimDueAsync(UtcNow, BatchSize, Lease, cancellationToken);
        if (due.Count == 0)
            return OutboxRound.Empty;

        // Background work has no HTTP request: without this span the e-mails would be invisible in the traces.
        using var batch = ShopTelemetry.ActivitySource.StartActivity("Outbox.ProcessDue");
        batch?.SetTag(ShopTelemetry.Tags.BatchSize, due.Count);

        var handled = 0;
        // When a message of this round is due again: the background work wakes up then, without asking the database.
        DateTime? nextDue = null;
        void DueAgainAt(DateTime? utc)
        {
            if (utc is { } at && (nextDue is null || at < nextDue))
                nextDue = at;
        }

        foreach (var message in due)
        {
            // The rest of the round would not fit into the lease: stop, the messages are due again once it runs out.
            if (message.LockedUntilUtc - UtcNow < SendTimeout)
            {
                LogLeaseTooShort(due.Count - handled);
                DueAgainAt(message.LockedUntilUtc);
                break;
            }

            // Until when the database holds this message for us – what counts if the save below fails.
            var leaseEnd = message.LockedUntilUtc;

            using var send = ShopTelemetry.ActivitySource.StartActivity("Outbox.Send");
            send?.SetTag(ShopTelemetry.Tags.MessageId, message.Id);
            send?.SetTag(ShopTelemetry.Tags.MessageType, message.Type);

            using var timeout = new CancellationTokenSource(SendTimeout);
            using var sendCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
            try
            {
                // Composed inside the timeout: an account e-mail asks Identity for its token now, not when it was queued.
                var email = await ComposeAsync(message, sendCancellation.Token);
                if (email is null)
                {
                    // Not needed any more (the user is gone, blocked or already confirmed): done, nothing to send.
                    message.MarkSent(UtcNow);
                    LogSkipped(message.Id, message.Type);
                    Handled(send, OutboxOutcomes.Skipped);
                }
                else
                {
                    await emailSender.SendAsync(email, sendCancellation.Token);
                    message.MarkSent(UtcNow);
                    Handled(send, OutboxOutcomes.Sent);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                var error = ex is OperationCanceledException && timeout.IsCancellationRequested
                    ? $"Timeout: no answer from the e-mail service within {SendTimeout.TotalSeconds:0} s."
                    : $"{ex.GetType().Name}: {ex.Message}";
                message.MarkFailed(error, UtcNow);
                send?.AddException(ex);
                // Only ids and types: the payload contains personal data.
                if (message.FailedAtUtc is null)
                {
                    LogSendFailed(ex, message.Id, message.Type, message.Attempts);
                    Handled(send, OutboxOutcomes.Retry);
                    DueAgainAt(message.NextAttemptAtUtc);
                }
                else
                {
                    LogGivenUp(ex, message.Id, message.Type, message.Attempts);
                    Handled(send, OutboxOutcomes.GivenUp);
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
                DueAgainAt(leaseEnd);
            }

            handled++;
        }

        return new OutboxRound(handled, nextDue);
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

    private async Task<EmailMessage?> ComposeAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        if (message.Type == OrderEventMessage.MessageType)
            return OrderEmailComposer.Compose(OrderEventMessage.Deserialize(message.Payload));

        if (message.Type.StartsWith(AccountEmailMessage.TypePrefix, StringComparison.Ordinal))
            return await accountEmails.ComposeAsync(AccountEmailMessage.Deserialize(message.Payload), cancellationToken);

        throw new JsonException($"Unknown outbox message type '{message.Type}'.");
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Outbox message {MessageId} ({Type}) could not be sent (attempt {Attempts}); it will be retried.")]
    private partial void LogSendFailed(Exception exception, Guid messageId, string type, int attempts);

    [LoggerMessage(Level = LogLevel.Error, Message = "Outbox message {MessageId} ({Type}) failed {Attempts} times and is given up.")]
    private partial void LogGivenUp(Exception exception, Guid messageId, string type, int attempts);

    [LoggerMessage(Level = LogLevel.Error, Message = "Outbox state of message {MessageId} could not be saved ({ErrorCode}); it may be sent again.")]
    private partial void LogSaveFailed(string errorCode, Guid messageId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The outbox lease is too short for the next send; {Count} claimed messages wait until it runs out.")]
    private partial void LogLeaseTooShort(int count);

    [LoggerMessage(Level = LogLevel.Information, Message = "Outbox message {MessageId} ({Type}) is not needed any more and was skipped.")]
    private partial void LogSkipped(Guid messageId, string type);

    [LoggerMessage(Level = LogLevel.Information, Message = "Deleted {Count} finished outbox messages past their retention.")]
    private partial void LogDeleted(int count);
}
