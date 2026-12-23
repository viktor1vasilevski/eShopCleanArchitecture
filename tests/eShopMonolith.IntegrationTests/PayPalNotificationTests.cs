using System.Net;
using System.Text;
using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Payment;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Infrastructure.Extensions;
using eShopMonolith.Infrastructure.Options;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace eShopMonolith.IntegrationTests;

/// <summary>Is a message from PayPal, and which payment is it about? No network, no database.</summary>
public sealed class PayPalNotificationTests : IDisposable
{
    private const string Approved = "CHECKOUT.ORDER.APPROVED";
    private const string Captured = "PAYMENT.CAPTURE.COMPLETED";
    private const string VerifyPath = "/verify-webhook-signature";

    private readonly FakePayPal _payPal = new();
    private readonly FakePayPalOrder _order = new("5O190127TN364715T", "30.00", "USD");
    private readonly CapturingLoggerProvider _logs = new();
    private readonly ServiceProvider _services;

    public PayPalNotificationTests() => _services = Build(_payPal.ClientId, _payPal.ClientSecret, _payPal.WebhookId);

    public void Dispose()
    {
        _services.Dispose();
        _logs.Dispose();
    }

    private ServiceProvider Build(string? clientId, string? clientSecret, string? webhookId)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["PayPalUs:ClientId"] = clientId,
            ["PayPalUs:ClientSecret"] = clientSecret,
            ["PayPalUs:WebhookId"] = webhookId,
        }).Build();
        var services = new ServiceCollection();
        services.AddLogging(l => l.SetMinimumLevel(LogLevel.Trace).AddProvider(_logs));
        services.AddSingleton(TimeProvider.System);
        services.AddPayments(configuration);
        services.AddHttpClient(PayPalOptions.HttpClientName, c => c.Timeout = TimeSpan.FromMilliseconds(500))
            .ConfigurePrimaryHttpMessageHandler(_payPal.CreateHandler);
        return services.BuildServiceProvider();
    }

    private Task<Result<string?>> ReadAsync(PaymentNotification message, ServiceProvider? services = null) =>
        (services ?? _services).GetRequiredService<IPaymentNotificationReader>().ReadAsync(message);

    // ---- Which payment ----

    [Theory]
    [InlineData(Approved)]
    [InlineData(Captured)]
    public async Task A_message_names_the_purchase(string eventType)
    {
        var read = await ReadAsync(_payPal.Message(eventType, _order));

        Assert.True(read.IsSuccess, read.Error.Code);
        Assert.Equal(_order.Id, read.Value);
    }

    [Theory]
    [InlineData("PAYMENT.CAPTURE.REFUNDED")]
    [InlineData("CUSTOMER.DISPUTE.CREATED")]
    public async Task Other_messages_ask_for_nothing(string eventType)
    {
        var read = await ReadAsync(_payPal.Message(eventType, _order));

        Assert.True(read.IsSuccess, read.Error.Code);
        Assert.Null(read.Value);
    }

    [Theory]
    [InlineData("""{"event_type":"CHECKOUT.ORDER.APPROVED"}""")]
    [InlineData("""{"event_type":"PAYMENT.CAPTURE.COMPLETED","resource":{"id":"C1"}}""")]
    public async Task A_genuine_message_without_the_purchase_is_left_to_the_background_work(string body)
    {
        var read = await ReadAsync(_payPal.Sign(body));

        Assert.True(read.IsSuccess, read.Error.Code);
        Assert.Null(read.Value);
        Assert.Contains(_logs.Entries, e => e.Level == LogLevel.Warning);
    }

    [Fact]
    public async Task The_message_reaches_PayPal_letter_by_letter()
    {
        // Spaces, an escaped slash, a number that would be written differently, and a letter that would be escaped.
        const string body = """{ "event_type" : "CHECKOUT.ORDER.APPROVED",  "resource":{"id":"5O1","x":1.50,"url":"a\/b","name":"Вики"} }""";

        Assert.Equal("5O1", (await ReadAsync(_payPal.Sign(body))).Value);
    }

    [Fact]
    public async Task A_repeated_message_is_understood_again()
    {
        var message = _payPal.Message(Approved, _order);

        Assert.Equal(_order.Id, (await ReadAsync(message)).Value);
        Assert.Equal(_order.Id, (await ReadAsync(message)).Value);
    }

    // ---- Not from PayPal ----

    [Fact]
    public async Task A_changed_message_is_not_genuine()
    {
        var message = _payPal.Message(Approved, _order);
        var changed = Encoding.UTF8.GetString(message.Body.Span).Replace(_order.Id, "5O190127TN364715X", StringComparison.Ordinal);

        Assert.Equal(PaymentErrors.NotificationNotGenuine, (await ReadAsync(message with { Body = Encoding.UTF8.GetBytes(changed) })).Error);
    }

    [Fact]
    public async Task A_message_for_another_webhook_is_not_genuine_and_the_log_says_where_to_look()
    {
        using var services = Build(_payPal.ClientId, _payPal.ClientSecret, "another-webhook");

        Assert.Equal(PaymentErrors.NotificationNotGenuine, (await ReadAsync(_payPal.Message(Approved, _order), services)).Error);
        Assert.Contains(_logs.Entries, e => e.Level == LogLevel.Warning && e.Message.Contains("PayPalUs:WebhookId", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Paypal-Transmission-Id")]
    [InlineData("Paypal-Transmission-Time")]
    [InlineData("Paypal-Transmission-Sig")]
    [InlineData("Paypal-Cert-Url")]
    [InlineData("Paypal-Auth-Algo")]
    public async Task Without_a_full_signature_PayPal_is_not_even_asked(string missing)
    {
        var message = _payPal.Message(Approved, _order);
        var headers = message.Headers.Where(h => h.Key != missing).ToDictionary();

        Assert.Equal(PaymentErrors.NotificationNotGenuine, (await ReadAsync(message with { Headers = headers })).Error);
        Assert.Empty(_payPal.Requests);
    }

    [Theory]
    [InlineData("")]
    [InlineData("hello")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("""{"event_type":5}""")]
    [InlineData("""{"event_type":"CHECKOUT.ORDER.APPROVED"} {}""")]
    public async Task What_is_not_a_message_is_not_passed_on(string body)
    {
        Assert.Equal(PaymentErrors.NotificationNotGenuine, (await ReadAsync(_payPal.Sign(body))).Error);
        Assert.Empty(_payPal.Requests);
    }

    [Fact]
    public async Task Broken_letters_are_not_a_message()
    {
        byte[] body = [.. "{\"event_type\":\""u8, 0xFF, 0xFE, .. "\"}"u8];

        Assert.Equal(PaymentErrors.NotificationNotGenuine, (await ReadAsync(_payPal.Message(Approved, _order) with { Body = body })).Error);
    }

    [Fact]
    public async Task A_message_PayPal_does_not_want_to_check_is_not_genuine()
    {
        _payPal.AnswerNext(VerifyPath, HttpStatusCode.BadRequest, FakePayPal.Problem("VALIDATION_ERROR", "INVALID_STRING_LENGTH"));

        Assert.Equal(PaymentErrors.NotificationNotGenuine, (await ReadAsync(_payPal.Message(Approved, _order))).Error);
    }

    [Theory]
    [InlineData("paypal-transmission-id")]
    [InlineData("PAYPAL-TRANSMISSION-ID")]
    public async Task Header_names_come_in_any_case(string name)
    {
        var message = _payPal.Message(Approved, _order);
        var headers = message.Headers.ToDictionary(h => h.Key == "Paypal-Transmission-Id" ? name : h.Key, h => h.Value);

        Assert.True((await ReadAsync(message with { Headers = headers })).IsSuccess);
    }

    // ---- PayPal does not say ----

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, "")]
    [InlineData(HttpStatusCode.TooManyRequests, "")]
    [InlineData(HttpStatusCode.OK, "<html>Maintenance</html>")]
    [InlineData(HttpStatusCode.OK, "{}")]
    [InlineData(HttpStatusCode.OK, """{"verification_status":"MAYBE"}""")]
    public async Task Without_a_clear_answer_nobody_knows(HttpStatusCode status, string body)
    {
        _payPal.AnswerNext(VerifyPath, status, body);

        Assert.Equal(PaymentErrors.ProviderUnavailable, (await ReadAsync(_payPal.Message(Approved, _order))).Error);
    }

    // ---- Secrets and settings ----

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Nothing_of_the_message_or_the_keys_is_logged_even_at_the_lowest_level(bool isGenuine)
    {
        var message = _payPal.Message(Approved, _order);
        Assert.Contains(FakePayPal.PayerEmail, Encoding.UTF8.GetString(message.Body.Span), StringComparison.Ordinal);
        if (!isGenuine)
            message = message with { Body = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(message.Body.Span) + " ") };

        await ReadAsync(message);

        string[] secrets = [FakePayPal.PayerEmail, _payPal.ClientId, _payPal.ClientSecret, .. _payPal.IssuedTokens, .. message.Headers.Values];
        Assert.NotEmpty(_payPal.IssuedTokens);
        Assert.All(_logs.Entries, e => Assert.DoesNotContain(secrets, s => e.Message.Contains(s, StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Without_a_webhook_id_the_shop_is_not_told(bool hasKeys)
    {
        using var services = hasKeys ? Build(_payPal.ClientId, _payPal.ClientSecret, " ") : Build(null, null, null);

        Assert.False(services.GetRequiredService<IPaymentNotificationReader>().IsEnabled);
        Assert.Equal(hasKeys, services.GetRequiredService<IPaymentGateway>().IsEnabled);
        Assert.NotNull(services.GetRequiredService<IOptions<PayPalOptions>>().Value);
    }

    [Fact]
    public void A_webhook_id_without_the_keys_is_a_mistake()
    {
        using var services = Build(null, null, _payPal.WebhookId);

        Assert.Throws<OptionsValidationException>(() => services.GetRequiredService<IOptions<PayPalOptions>>().Value);
    }
}
