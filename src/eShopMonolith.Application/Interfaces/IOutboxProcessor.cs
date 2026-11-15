using eShopMonolith.Application.Messaging;

namespace eShopMonolith.Application.Interfaces;

/// <summary>Sends the outbox messages that are due and removes old finished ones. Called by the background work.</summary>
public interface IOutboxProcessor
{
    /// <summary>
    /// Claims and sends one batch of due messages. Returns how many were handled (sent or failed) and when the earliest
    /// of them is due again (<see cref="OutboxRound.NextDueAtUtc"/>).
    /// </summary>
    Task<OutboxRound> ProcessDueAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes messages sent longer than <paramref name="sentRetention"/> ago and messages given up longer than
    /// <paramref name="failedRetention"/> ago. They contain the customer's e-mail address: kept only while useful.
    /// Returns how many were deleted.
    /// </summary>
    Task<int> DeleteFinishedAsync(TimeSpan sentRetention, TimeSpan failedRetention, CancellationToken cancellationToken = default);
}
