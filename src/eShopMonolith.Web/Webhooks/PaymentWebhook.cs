using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Payment;
using eShopMonolith.Web.Extensions;
using eShopMonolith.Web.Options;

namespace eShopMonolith.Web.Webhooks;

/// <summary>
/// PayPal tells the shop that something happened to a payment. The address is public: who is speaking, the use case finds
/// out. PayPal sends everything but a 2xx again, for three days, so the shop needs no queue of its own.
/// </summary>
public static partial class PaymentWebhook
{
    public const string Path = "/webhooks/paypal";

    /// <summary>PayPal's messages have a few kilobytes.</summary>
    private const int MaxMessageBytes = 64 * 1024;

    private const string SignatureHeaderPrefix = "PAYPAL-";

    /// <summary>After <c>UseStatusCodePages…</c>. Without a webhook id the address is a 404.</summary>
    public static IApplicationBuilder UsePaymentWebhook(this IApplicationBuilder app) =>
        app.UseProgramAddress(Path, context => context.RequestServices.GetRequiredService<IPaymentNotificationService>().IsAvailable);

    // Not a controller: no form, no cookie and so no anti-forgery token.
    public static void MapPaymentWebhook(this IEndpointRouteBuilder endpoints) => endpoints.MapPost(Path, HandleAsync)
        .AllowAnonymous()
        .RequireRateLimiting(RateLimitPolicies.Webhook);

    private static async Task<IResult> HandleAsync(
        HttpRequest request, IPaymentNotificationService notifications, ILoggerFactory loggers, CancellationToken cancellationToken)
    {
        try
        {
            if (await ReadAsync(request, cancellationToken) is not { } message)
                return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);

            var handled = await notifications.HandleAsync(message, cancellationToken);
            return Results.StatusCode(
                handled.IsSuccess ? StatusCodes.Status200OK
                : handled.Error == PaymentErrors.NotificationNotGenuine ? StatusCodes.Status400BadRequest
                : StatusCodes.Status503ServiceUnavailable);
        }
        // Mostly a database that is still waking up. A sender who hung up gets no answer anyway.
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            LogNotHandled(loggers.CreateLogger(typeof(PaymentWebhook).FullName!), exception);
            return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
        }
    }

    /// <summary><c>null</c> if it is too large. The length it claims is not enough: a sender may leave it out.</summary>
    private static async Task<PaymentNotification?> ReadAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        if (request.ContentLength > MaxMessageBytes)
            return null;

        var buffer = new byte[MaxMessageBytes + 1];
        var length = await request.Body.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, cancellationToken);
        if (length > MaxMessageBytes)
            return null;

        var headers = request.Headers
            .Where(h => h.Key.StartsWith(SignatureHeaderPrefix, StringComparison.OrdinalIgnoreCase))
            .ToDictionary(h => h.Key, h => h.Value.ToString(), StringComparer.OrdinalIgnoreCase);
        return new PaymentNotification(headers, buffer.AsMemory(0, length));
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "A message about a payment was not handled; the provider is asked to send it again.")]
    private static partial void LogNotHandled(ILogger logger, Exception exception);
}
