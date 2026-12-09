using eShopMonolith.Application.Messaging;

namespace eShopMonolith.Application.Interfaces;

public interface IOutboxProcessor
{
    /// <summary>One batch. Returns how many were handled and when the earliest is due again.</summary>
    Task<OutboxRound> ProcessDueAsync(CancellationToken cancellationToken = default);

    /// <summary>They contain the customer's e-mail address: kept only while useful.</summary>
    Task<int> DeleteFinishedAsync(TimeSpan sentRetention, TimeSpan failedRetention, CancellationToken cancellationToken = default);
}
