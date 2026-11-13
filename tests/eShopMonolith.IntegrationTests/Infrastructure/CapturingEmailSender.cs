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
    public Task<EmailMessage> WaitForAsync(string subject, TimeSpan? timeout = null) =>
        WaitForAsync(e => e.Subject == subject, $"\"{subject}\"", timeout);

    /// <summary>Waits until an e-mail with this subject was sent to <paramref name="to"/> (many tests share the subject).</summary>
    public Task<EmailMessage> WaitForAsync(string subject, string to, TimeSpan? timeout = null) =>
        WaitForAsync(e => e.Subject == subject && e.To == to, $"\"{subject}\" to this address", timeout);

    private async Task<EmailMessage> WaitForAsync(Func<EmailMessage, bool> match, string description, TimeSpan? timeout)
    {
        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(15));
        while (DateTime.UtcNow < deadline)
        {
            if (_sent.FirstOrDefault(match) is { } email)
                return email;
            await Task.Delay(100);
        }

        throw new TimeoutException($"No e-mail {description} was sent.");
    }
}
