using eShopMonolith.Application.Messaging;

namespace eShopMonolith.Application.Interfaces;

/// <summary>Sends an e-mail. Throws if it could not be sent (the outbox then retries it).</summary>
public interface IEmailSender
{
    Task SendAsync(EmailMessage email, CancellationToken cancellationToken = default);
}
