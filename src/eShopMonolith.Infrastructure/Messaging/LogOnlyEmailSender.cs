using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Messaging;
using Microsoft.Extensions.Logging;

namespace eShopMonolith.Infrastructure.Messaging;

/// <summary>Used when no e-mail service is configured (locally, in tests): logs the subject only – never the address.</summary>
internal sealed partial class LogOnlyEmailSender(ILogger<LogOnlyEmailSender> logger) : IEmailSender
{
    public Task SendAsync(EmailMessage email, CancellationToken cancellationToken = default)
    {
        LogEmail(email.Subject);
        return Task.CompletedTask;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "[log-only e-mail] \"{Subject}\"")]
    private partial void LogEmail(string subject);
}
