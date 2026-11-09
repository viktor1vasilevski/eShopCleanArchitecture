using System.Collections.Concurrent;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Messaging;

namespace eShopMonolith.IntegrationTests.Infrastructure;

/// <summary>Replaces the real e-mail sender in the tests and keeps every e-mail the outbox sends.</summary>
public sealed class CapturingEmailSender : IEmailSender
{
    private readonly ConcurrentQueue<EmailMessage> _sent = new();

    public IReadOnlyCollection<EmailMessage> Sent => _sent;

    public Task SendAsync(EmailMessage email, CancellationToken cancellationToken = default)
    {
        _sent.Enqueue(email);
        return Task.CompletedTask;
    }

    /// <summary>Waits (polling, with a timeout – never a fixed sleep) until an e-mail with this subject was sent.</summary>
    public async Task<EmailMessage> WaitForAsync(string subject, TimeSpan? timeout = null)
    {
        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(15));
        while (DateTime.UtcNow < deadline)
        {
            if (_sent.FirstOrDefault(e => e.Subject == subject) is { } email)
                return email;
            await Task.Delay(100);
        }

        throw new TimeoutException($"No e-mail \"{subject}\" was sent.");
    }
}
