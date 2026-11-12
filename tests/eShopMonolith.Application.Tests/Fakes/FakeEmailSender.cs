using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Messaging;

namespace eShopMonolith.Application.Tests.Fakes;

/// <summary>Keeps the e-mails it was asked to send; fails for subjects listed in <see cref="FailFor"/>.</summary>
internal sealed class FakeEmailSender : IEmailSender
{
    public List<EmailMessage> Sent { get; } = [];

    public HashSet<string> FailFor { get; } = [];

    /// <summary>Runs before each send, e.g. to move the clock or to hang like a slow e-mail service.</summary>
    public Func<EmailMessage, CancellationToken, Task>? BeforeSend { get; set; }

    public async Task SendAsync(EmailMessage email, CancellationToken cancellationToken = default)
    {
        if (BeforeSend is not null)
            await BeforeSend(email, cancellationToken);

        if (FailFor.Any(email.Subject.Contains))
            throw new InvalidOperationException("The e-mail service is down.");

        Sent.Add(email);
    }
}
