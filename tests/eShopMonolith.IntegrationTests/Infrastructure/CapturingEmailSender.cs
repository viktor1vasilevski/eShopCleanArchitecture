using System.Collections.Concurrent;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Messaging;

namespace eShopMonolith.IntegrationTests.Infrastructure;

/// <summary>Replaces the real e-mail sender in the tests and keeps every e-mail the outbox sends.</summary>
public sealed class CapturingEmailSender : IEmailSender
{
    private readonly ConcurrentQueue<EmailMessage> _sent = new();
    private Func<EmailMessage, bool>? _failOnce;

    public IReadOnlyCollection<EmailMessage> Sent => _sent;

    /// <summary>The next e-mail that matches fails once (the e-mail service is down for a moment); later sends work.</summary>
    public void FailOnce(Func<EmailMessage, bool> match) => _failOnce = match;

    public Task SendAsync(EmailMessage email, CancellationToken cancellationToken = default)
    {
        if (_failOnce is { } match && match(email) && Interlocked.CompareExchange(ref _failOnce, null, match) == match)
            throw new HttpRequestException("The e-mail service is not reachable (test).");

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
