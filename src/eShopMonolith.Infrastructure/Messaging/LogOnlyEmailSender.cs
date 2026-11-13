using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Messaging;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace eShopMonolith.Infrastructure.Messaging;

/// <summary>
/// Used when no e-mail service is configured (locally, in tests): logs the subject only – never the address.
/// <b>Development only</b> it logs the body as well, so the developer can open the links of the account e-mails
/// (confirm, reset). Those bodies contain a token: anywhere else that would be a secret in the logs.
/// </summary>
internal sealed partial class LogOnlyEmailSender(ILogger<LogOnlyEmailSender> logger, IHostEnvironment environment) : IEmailSender
{
    public Task SendAsync(EmailMessage email, CancellationToken cancellationToken = default)
    {
        if (environment.IsDevelopment())
            LogEmailWithBody(email.Subject, email.Body);
        else
            LogEmail(email.Subject);

        return Task.CompletedTask;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "[log-only e-mail] \"{Subject}\"")]
    private partial void LogEmail(string subject);

    [LoggerMessage(Level = LogLevel.Information, Message = "[log-only e-mail, Development] \"{Subject}\"\n{Body}")]
    private partial void LogEmailWithBody(string subject, string body);
}
