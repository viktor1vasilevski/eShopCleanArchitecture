using System.Text.Json;
using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Payment;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Infrastructure.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace eShopMonolith.Infrastructure.Payments;

/// <summary>
/// PayPal's webhook messages. PayPal itself is asked whether it sent one: checking the signature here would save that
/// call, but then the shop would have to download a certificate and decide whether to trust it.
/// </summary>
internal sealed partial class PayPalNotificationReader(
    PayPalClient client, IOptions<PayPalOptions> options, ILogger<PayPalNotificationReader> logger) : IPaymentNotificationReader
{
    private const string WebhookIdSetting = $"{PayPalOptions.SectionName}:{nameof(PayPalOptions.WebhookId)}";

    public bool IsEnabled => true;

    public async Task<Result<string?>> ReadAsync(PaymentNotification notification, CancellationToken cancellationToken = default)
    {
        // Noise from strangers ends here, without a question to PayPal.
        if (Parse(notification.Body) is not { } message || SignatureOf(notification) is not { } signature)
            return Result.Failure<string?>(PaymentErrors.NotificationNotGenuine);

        var answer = await client.SendAsync<PayPalSignatureAnswer>(
            HttpMethod.Post, "v1/notifications/verify-webhook-signature", null, signature, cancellationToken);
        if (answer.IsFailure)
            return Result.Failure<string?>(answer.Error);

        var status = (int)answer.Value.Status;
        switch (answer.Value.Body?.VerificationStatus)
        {
            case "SUCCESS":
                return Result.Success(PurchaseOf(message));
            case "FAILURE":
            case null when status is >= 400 and < 500: // PayPal does not even want to check it.
                LogNotGenuine(status, answer.Value.Problem?.Issue, WebhookIdSetting);
                return Result.Failure<string?>(PaymentErrors.NotificationNotGenuine);
            default:
                LogUnclear(status);
                return Result.Failure<string?>(PaymentErrors.ProviderUnavailable);
        }
    }

    private string? PurchaseOf(PayPalEvent message)
    {
        string? purchase;
        switch (message.EventType)
        {
            case "CHECKOUT.ORDER.APPROVED":
                purchase = message.Resource?.Id;
                break;
            // Its own id is that of the money.
            case "PAYMENT.CAPTURE.COMPLETED":
                purchase = message.Resource?.SupplementaryData?.RelatedIds?.OrderId;
                break;
            default:
                return null;
        }

        if (purchase is null)
            LogNoPurchase(message.EventType);
        return purchase;
    }

    private static PayPalEvent? Parse(ReadOnlyMemory<byte> body)
    {
        try
        {
            return JsonSerializer.Deserialize<PayPalEvent>(body.Span, PayPalJson.Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private PayPalSignatureCheck? SignatureOf(PaymentNotification notification)
    {
        return Header("AUTH-ALGO") is { } algorithm && Header("CERT-URL") is { } certificate
            && Header("TRANSMISSION-ID") is { } id && Header("TRANSMISSION-SIG") is { } signature && Header("TRANSMISSION-TIME") is { } time
            ? new PayPalSignatureCheck(algorithm, certificate, id, signature, time, options.Value.WebhookId!, notification.Body)
            : null;

        string? Header(string name) => notification.Headers
            .FirstOrDefault(h => string.Equals(h.Key, $"PAYPAL-{name}", StringComparison.OrdinalIgnoreCase)).Value;
    }

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "PayPal does not confirm a message sent in its name (status {Status}, issue {Issue}). Many of these: check {Setting}.")]
    private partial void LogNotGenuine(int status, string? issue, string setting);

    [LoggerMessage(Level = LogLevel.Warning, Message = "PayPal did not say whether a message is genuine (status {Status}).")]
    private partial void LogUnclear(int status);

    [LoggerMessage(Level = LogLevel.Warning, Message = "PayPal's message {EventType} does not say which purchase it is about.")]
    private partial void LogNoPurchase(string eventType);
}
