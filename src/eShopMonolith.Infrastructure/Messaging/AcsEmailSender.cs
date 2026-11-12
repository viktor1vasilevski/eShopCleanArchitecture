using Azure;
using Azure.Communication.Email;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Infrastructure.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using EmailMessage = eShopMonolith.Application.Messaging.EmailMessage;

namespace eShopMonolith.Infrastructure.Messaging;

/// <summary>
/// Sends the e-mail through Azure Communication Services (managed identity, no keys). <see cref="WaitUntil.Started"/>:
/// returns as soon as the service has accepted the e-mail; it delivers on its own.
/// </summary>
internal sealed partial class AcsEmailSender(
    EmailClient client,
    IOptions<EmailOptions> options,
    ILogger<AcsEmailSender> logger) : IEmailSender
{
    public async Task SendAsync(EmailMessage email, CancellationToken cancellationToken = default)
    {
        var message = new Azure.Communication.Email.EmailMessage(
            senderAddress: options.Value.SenderAddress!,
            recipientAddress: email.To,
            content: new EmailContent(email.Subject) { PlainText = email.Body });

        EmailSendOperation operation;
        try
        {
            operation = await client.SendAsync(WaitUntil.Started, message, cancellationToken);
        }
        catch (RequestFailedException ex)
        {
            // Rethrown without the original: its text can contain the recipient's address, and it would be logged.
            throw new EmailSendException($"Azure Communication Services refused the e-mail: HTTP {ex.Status} {ex.ErrorCode}.");
        }

        LogAccepted(email.Subject, operation.Id);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "E-mail \"{Subject}\" accepted by Azure Communication Services (operation {OperationId}).")]
    private partial void LogAccepted(string subject, string operationId);
}
