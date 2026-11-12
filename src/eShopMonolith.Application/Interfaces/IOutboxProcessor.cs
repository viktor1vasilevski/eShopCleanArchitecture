namespace eShopMonolith.Application.Interfaces;

/// <summary>Sends the outbox messages that are due. Called again and again by a background service.</summary>
public interface IOutboxProcessor
{
    /// <summary>Returns how many messages were handled (sent or failed) in this round.</summary>
    Task<int> ProcessDueAsync(CancellationToken cancellationToken = default);
}
