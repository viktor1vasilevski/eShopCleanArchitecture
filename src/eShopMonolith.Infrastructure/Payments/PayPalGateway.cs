using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Payment;
using eShopMonolith.Application.Responses.Payment;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Infrastructure.Options;
using Microsoft.Extensions.Logging;

namespace eShopMonolith.Infrastructure.Payments;

/// <summary>
/// PayPal's Orders v2 and Payments v2, over plain HTTP: four calls do not need an SDK. Every request that changes
/// something carries a <c>PayPal-Request-Id</c>, so PayPal does it once – but it remembers the id only for hours (6 for an
/// order), so whatever may be repeated later asks for the state first.
/// </summary>
internal sealed partial class PayPalGateway(
    IHttpClientFactory clients, PayPalAccessTokens tokens, ILogger<PayPalGateway> logger) : IPaymentGateway
{
    private const string BrandName = "eShopMonolith";

    public bool IsEnabled => true;

    public string Provider => "PayPal";

    public Uri PageOrigin => PayPalSandbox.Pages;

    public async Task<Result<StartedPayment>> StartAsync(PaymentStart start, CancellationToken cancellationToken = default)
    {
        var body = new
        {
            Intent = "CAPTURE",
            PurchaseUnits = new[]
            {
                new
                {
                    CustomId = start.PaymentId.ToString("N"),
                    Description = $"Order {start.OrderNumber}",
                    Amount = Money(start.Amount, start.Currency),
                },
            },
            PaymentSource = new
            {
                Paypal = new
                {
                    ExperienceContext = new
                    {
                        BrandName,
                        // The shop has the address; PayPal does not need it.
                        ShippingPreference = "NO_SHIPPING",
                        // No bank transfers that take days: the order holds stock.
                        PaymentMethodPreference = "IMMEDIATE_PAYMENT_REQUIRED",
                        UserAction = "PAY_NOW",
                        ReturnUrl = start.Links.Approved.AbsoluteUri,
                        CancelUrl = start.Links.Cancelled.AbsoluteUri,
                    },
                },
            },
        };

        var answer = await SendAsync<PayPalOrder>(
            HttpMethod.Post, "v2/checkout/orders", start.PaymentId.ToString("N"), body, cancellationToken);
        if (answer.IsFailure)
            return Result.Failure<StartedPayment>(answer.Error);

        var order = answer.Value.Body;
        // PayPal's documentation knows both names for the link.
        var link = order?.Links?.FirstOrDefault(l => l.Rel is "payer-action" or "approve")?.Href;
        return order?.Id is { } id && IsPayPalPage(link)
            ? Result.Success(new StartedPayment(id, link!))
            : Rejected<StartedPayment, PayPalOrder>("start", answer.Value);
    }

    public async Task<Result<ProviderPayment>> GetAsync(string providerReference, CancellationToken cancellationToken = default)
    {
        var answer = await SendAsync<PayPalOrder>(HttpMethod.Get, OrderPath(providerReference), null, null, cancellationToken);
        if (answer.IsFailure)
            return Result.Failure<ProviderPayment>(answer.Error);

        // PayPal forgets an order nobody paid.
        return answer.Value.Status == HttpStatusCode.NotFound
            ? Result.Success(NoMoney(ProviderPaymentStatus.NotPaid))
            : Read("get", answer.Value);
    }

    public async Task<Result<ProviderPayment>> CaptureAsync(string providerReference, CancellationToken cancellationToken = default)
    {
        var answer = await SendAsync<PayPalOrder>(
            HttpMethod.Post, $"{OrderPath(providerReference)}/capture", $"capture-{providerReference}", new { }, cancellationToken);
        if (answer.IsFailure)
            return Result.Failure<ProviderPayment>(answer.Error);

        if (answer.Value.Status == HttpStatusCode.UnprocessableEntity)
        {
            if (answer.Value.Problem?.Issue == "ORDER_ALREADY_CAPTURED")
                return await GetAsync(providerReference, cancellationToken);

            // Not approved, card declined, …: whatever the reason, a request PayPal did not process took nothing.
            LogCaptureRefused(providerReference, answer.Value.Problem?.Issue, answer.Value.Problem?.DebugId);
            return Result.Success(NoMoney(ProviderPaymentStatus.NotPaid));
        }

        var payment = Read("capture", answer.Value);
        // Accepted, not finished: "approved" would read as "nothing happened".
        return payment is { IsSuccess: true, Value.Status: ProviderPaymentStatus.Approved }
            ? Result.Success(NoMoney(ProviderPaymentStatus.Pending))
            : payment;
    }

    public async Task<Result<RefundOutcome>> RefundAsync(PaymentRefund refund, CancellationToken cancellationToken = default)
    {
        var path = $"v2/payments/captures/{Uri.EscapeDataString(refund.CaptureReference)}";
        var capture = await SendAsync<PayPalCapture>(HttpMethod.Get, path, null, null, cancellationToken);
        if (capture.IsFailure)
            return Result.Failure<RefundOutcome>(capture.Error);
        if (capture.Value.Body?.Status is not { } status)
            return Rejected<RefundOutcome, PayPalCapture>("refund", capture.Value);
        if (status == "REFUNDED")
            return Result.Success(RefundOutcome.Refunded);

        var answer = await SendAsync<PayPalRefund>(
            HttpMethod.Post, $"{path}/refund", $"refund-{refund.PaymentId:N}",
            new { Amount = Money(refund.Amount, refund.Currency) }, cancellationToken);
        if (answer.IsFailure)
            return Result.Failure<RefundOutcome>(answer.Error);

        if (answer.Value.Status == HttpStatusCode.UnprocessableEntity)
        {
            LogRefundRefused(refund.CaptureReference, answer.Value.Problem?.Issue, answer.Value.Problem?.DebugId);
            return Result.Success(RefundOutcome.Refused);
        }

        return answer.Value.Body?.Status switch
        {
            "COMPLETED" => Result.Success(RefundOutcome.Refunded),
            "PENDING" => Result.Success(RefundOutcome.Pending),
            "FAILED" or "CANCELLED" => Result.Success(RefundOutcome.Refused),
            _ => Rejected<RefundOutcome, PayPalRefund>("refund", answer.Value),
        };
    }

    /// <summary>A state PayPal adds one day must not be guessed: it is a rejected answer until somebody maps it.</summary>
    private Result<ProviderPayment> Read(string operation, Answer<PayPalOrder> answer)
    {
        switch (answer.Body?.Status)
        {
            case "CREATED" or "SAVED" or "PAYER_ACTION_REQUIRED" or "VOIDED":
                return Result.Success(NoMoney(ProviderPaymentStatus.NotPaid));
            case "APPROVED":
                return Result.Success(NoMoney(ProviderPaymentStatus.Approved));
            // Of the order. The money itself may still be checked, or was declined.
            case "COMPLETED" when answer.Body.PurchaseUnits is [{ Payments.Captures: [var capture, ..] }, ..]:
                return ReadMoney(capture) is { } payment ? Result.Success(payment) : Rejected<ProviderPayment, PayPalOrder>(operation, answer);
            default:
                return Rejected<ProviderPayment, PayPalOrder>(operation, answer);
        }
    }

    private static ProviderPayment? ReadMoney(PayPalCapture capture) => capture switch
    {
        { Status: "COMPLETED" or "PARTIALLY_REFUNDED", Id: { } id, Amount: { CurrencyCode: { } currency, Value: { } value } }
            when decimal.TryParse(value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount) =>
            new ProviderPayment(ProviderPaymentStatus.Completed, id, amount, currency),
        { Status: "PENDING" } => NoMoney(ProviderPaymentStatus.Pending),
        // Refunded = by hand, at PayPal, before the shop knew of the money: the shop has none.
        { Status: "DECLINED" or "FAILED" or "REFUNDED" } => NoMoney(ProviderPaymentStatus.NotPaid),
        _ => null,
    };

    private static ProviderPayment NoMoney(ProviderPaymentStatus status) => new(status, null, 0m, string.Empty);

    private static PayPalMoney Money(decimal amount, string currency) =>
        new(currency, amount.ToString("0.00", CultureInfo.InvariantCulture));

    private static string OrderPath(string reference) => $"v2/checkout/orders/{Uri.EscapeDataString(reference)}";

    /// <summary>The customer's browser is sent there: only to PayPal, whatever the answer says.</summary>
    private static bool IsPayPalPage(string? link) =>
        Uri.TryCreate(link, UriKind.Absolute, out var url) && url.GetLeftPart(UriPartial.Authority) == PayPalSandbox.Pages.GetLeftPart(UriPartial.Authority);

    private Result<T> Rejected<T, TBody>(string operation, Answer<TBody> answer)
    {
        LogRejected(operation, (int)answer.Status, answer.Problem?.Issue, answer.Problem?.DebugId);
        return Result.Failure<T>(PaymentErrors.ProviderRejected);
    }

    /// <summary>Succeeds with whatever PayPal says about this request; fails when it says nothing.</summary>
    private async Task<Result<Answer<T>>> SendAsync<T>(
        HttpMethod method, string path, string? requestId, object? body, CancellationToken cancellationToken)
        where T : class
    {
        var operation = $"{method} {path}";
        try
        {
            using var client = clients.CreateClient(PayPalOptions.HttpClientName);
            var token = await tokens.GetAsync(refused: null, cancellationToken);
            var response = await SendOnceAsync(client, method, path, requestId, body, token, cancellationToken);
            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                response.Dispose();
                token = await tokens.GetAsync(refused: token, cancellationToken);
                response = await SendOnceAsync(client, method, path, requestId, body, token, cancellationToken);
            }

            using (response)
            {
                if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.TooManyRequests || (int)response.StatusCode >= 500)
                {
                    LogUnavailable(null, operation, (int)response.StatusCode);
                    return Result.Failure<Answer<T>>(PaymentErrors.ProviderUnavailable);
                }

                return Result.Success(response.IsSuccessStatusCode
                    ? new Answer<T>(response.StatusCode, await ReadJsonAsync<T>(response, cancellationToken), null)
                    : new Answer<T>(response.StatusCode, null, await ReadJsonAsync<PayPalProblem>(response, cancellationToken)));
            }
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            LogUnavailable(ex, operation, null);
            return Result.Failure<Answer<T>>(PaymentErrors.ProviderUnavailable);
        }
        catch (HttpRequestException ex)
        {
            LogUnavailable(ex, operation, (int?)ex.StatusCode);
            return Result.Failure<Answer<T>>(PaymentErrors.ProviderUnavailable);
        }
    }

    private static async Task<HttpResponseMessage> SendOnceAsync(
        HttpClient client, HttpMethod method, string path, string? requestId, object? body, string token, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (requestId is not null)
            request.Headers.Add("PayPal-Request-Id", requestId);
        if (body is not null)
            request.Content = JsonContent.Create(body, options: PayPalJson.Options);

        return await client.SendAsync(request, cancellationToken);
    }

    /// <summary><c>null</c> if it is not JSON, e.g. a maintenance page: the callers treat that as a useless answer.</summary>
    private static async Task<T?> ReadJsonAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken)
        where T : class
    {
        try
        {
            return await response.Content.ReadFromJsonAsync<T>(PayPalJson.Options, cancellationToken);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private sealed record Answer<T>(HttpStatusCode Status, T? Body, PayPalProblem? Problem);

    [LoggerMessage(Level = LogLevel.Warning, Message = "PayPal did not answer {Operation} (status {Status}).")]
    private partial void LogUnavailable(Exception? exception, string operation, int? status);

    [LoggerMessage(Level = LogLevel.Warning, Message = "PayPal's answer to \"{Operation}\" does not help: status {Status}, issue {Issue}, debug id {DebugId}.")]
    private partial void LogRejected(string operation, int status, string? issue, string? debugId);

    [LoggerMessage(Level = LogLevel.Information, Message = "PayPal did not take the money of {Reference}: {Issue}, debug id {DebugId}.")]
    private partial void LogCaptureRefused(string reference, string? issue, string? debugId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "PayPal did not refund {CaptureReference}: {Issue}, debug id {DebugId}.")]
    private partial void LogRefundRefused(string captureReference, string? issue, string? debugId);
}
