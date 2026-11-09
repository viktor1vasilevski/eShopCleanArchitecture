using eShopMonolith.Application.Messaging;
using eShopMonolith.Domain.Entities;

namespace eShopMonolith.Application.Interfaces;

/// <summary>Outbox messages. Changes are saved by <see cref="IUnitOfWork"/>, together with the order change.</summary>
public interface IOutboxRepository : IRepository<OutboxMessage>
{
    /// <summary>Unsent, not given-up messages whose next attempt is due, oldest first (tracked, so they can be marked).</summary>
    Task<IReadOnlyList<OutboxMessage>> GetDueAsync(DateTime utcNow, int maxCount, CancellationToken cancellationToken = default);
}

/// <summary>Sends an e-mail. Throws if it could not be sent (the outbox then retries it).</summary>
public interface IEmailSender
{
    Task SendAsync(EmailMessage email, CancellationToken cancellationToken = default);
}

/// <summary>Sends the outbox messages that are due. Called again and again by a background service.</summary>
public interface IOutboxProcessor
{
    /// <summary>Returns how many messages were handled (sent or failed) in this round.</summary>
    Task<int> ProcessDueAsync(CancellationToken cancellationToken = default);
}
