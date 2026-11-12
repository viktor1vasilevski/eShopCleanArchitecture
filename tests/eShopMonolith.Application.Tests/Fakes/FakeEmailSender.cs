using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Messaging;

namespace eShopMonolith.Application.Tests.Fakes;

/// <summary>Keeps the e-mails it was asked to send; fails for subjects listed in <see cref="FailFor"/>.</summary>
internal sealed class FakeEmailSender : IEmailSender
{
    public List<EmailMessage> Sent { get; } = [];

    public HashSet<string> FailFor { get; } = [];

    public Task SendAsync(EmailMessage email, CancellationToken cancellationToken = default)
    {
        if (FailFor.Any(email.Subject.Contains))
            throw new InvalidOperationException("The e-mail service is down.");

        Sent.Add(email);
        return Task.CompletedTask;
    }
}
