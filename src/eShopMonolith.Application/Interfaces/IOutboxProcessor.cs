namespace eShopMonolith.Application.Interfaces;

/// <summary>Sends the outbox messages that are due and removes old finished ones. Called again and again by a background service.</summary>
public interface IOutboxProcessor
{
    /// <summary>Returns how many messages were handled (sent or failed) in this round.</summary>
    Task<int> ProcessDueAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes messages sent longer than <paramref name="sentRetention"/> ago and messages given up longer than
    /// <paramref name="failedRetention"/> ago. They contain the customer's e-mail address: kept only while useful.
    /// Returns how many were deleted.
    /// </summary>
    Task<int> DeleteFinishedAsync(TimeSpan sentRetention, TimeSpan failedRetention, CancellationToken cancellationToken = default);
}
