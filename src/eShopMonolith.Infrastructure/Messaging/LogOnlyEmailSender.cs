using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Messaging;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace eShopMonolith.Infrastructure.Messaging;

/// <summary>
/// Without an e-mail service: logs the subject, never the address. The body (with its token) only in
/// <b>Development</b>, so the developer can open the account links.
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
