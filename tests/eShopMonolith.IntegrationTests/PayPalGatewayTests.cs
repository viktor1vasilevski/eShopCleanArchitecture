using System.Net;
using System.Text.Json.Nodes;
using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Payment;
using eShopMonolith.Application.Responses.Payment;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Application.Settings;
using eShopMonolith.Infrastructure.Extensions;
using eShopMonolith.Infrastructure.Options;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace eShopMonolith.IntegrationTests;

/// <summary>What we say to PayPal and how we read its answers. No network, no database.</summary>
public sealed class PayPalGatewayTests : IDisposable
{
    private static readonly PaymentStart Start = new(
        Guid.NewGuid(), "2026-001000", 1234.5m, "USD",
        new PaymentReturnLinks(new Uri("https://shop.test/return?id=1"), new Uri("https://shop.test/cancel?id=1")));

    private readonly FakePayPal _payPal = new();
    private readonly CapturingLoggerProvider _logs = new();
    private readonly MovableClock _clock = new();
    private readonly ServiceProvider _services;
    private readonly IPaymentGateway _gateway;

    public PayPalGatewayTests()
    {
        _services = Build(_payPal.ClientId, _payPal.ClientSecret);
        _gateway = _services.GetRequiredService<IPaymentGateway>();
    }

    public void Dispose()
    {
        _services.Dispose();
        _logs.Dispose();
    }

    private ServiceProvider Build(string? clientId, string? clientSecret, string? holdTime = null)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["PayPalUs:ClientId"] = clientId,
            ["PayPalUs:ClientSecret"] = clientSecret,
            ["Payments:HoldTime"] = holdTime ?? "01:00:00",
        }).Build();
        var services = new ServiceCollection();
        services.AddLogging(l => l.SetMinimumLevel(LogLevel.Trace).AddProvider(_logs));
        services.AddSingleton<TimeProvider>(_clock);
        services.AddPayments(configuration);
        services.AddHttpClient(PayPalOptions.HttpClientName, c => c.Timeout = TimeSpan.FromMilliseconds(500))
            .ConfigurePrimaryHttpMessageHandler(_payPal.CreateHandler);
        return services.BuildServiceProvider();
    }

    private async Task<FakePayPalOrder> StartedAsync(string status = "PAYER_ACTION_REQUIRED")
    {
        var order = _payPal.Order((await _gateway.StartAsync(Start)).Value.ProviderReference);
        order.Status = status;
        return order;
    }

    private static PaymentRefund RefundOf(FakePayPalOrder order) => new(Start.PaymentId, order.CaptureId, 1234.5m, "USD");

    // ---- Start ----

    [Fact]
    public async Task Starting_tells_PayPal_the_amount_and_nothing_about_the_customer()
    {
        var started = await _gateway.StartAsync(Start);

        var order = _payPal.Order(started.Value.ProviderReference);
        Assert.Equal(order.ApprovalUrl, started.Value.ApprovalUrl);
        var request = Assert.Single(_payPal.RequestsTo("/orders"));
        Assert.Equal(Start.PaymentId.ToString("N"), request.RequestId);
        // The whole message, so a new field (an address, an e-mail) is a decision and not an accident.
        var expected = JsonNode.Parse($$"""
            {
              "intent": "CAPTURE",
              "purchase_units": [{
                "custom_id": "{{Start.PaymentId:N}}",
                "description": "Order 2026-001000",
                "amount": { "currency_code": "USD", "value": "1234.50" }
              }],
              "payment_source": { "paypal": { "experience_context": {
                "brand_name": "eShopMonolith",
                "shipping_preference": "NO_SHIPPING",
                "payment_method_preference": "IMMEDIATE_PAYMENT_REQUIRED",
                "user_action": "PAY_NOW",
                "return_url": "https://shop.test/return?id=1",
                "cancel_url": "https://shop.test/cancel?id=1"
              } } }
            }
            """);
        Assert.True(JsonNode.DeepEquals(expected, JsonNode.Parse(request.Body)), request.Body);
    }

    [Fact]
    public async Task Starting_twice_is_one_purchase() =>
        Assert.Equal((await _gateway.StartAsync(Start)).Value, (await _gateway.StartAsync(Start)).Value);

    [Theory]
    [InlineData("https://evil.test/checkoutnow?token=1")]
    [InlineData("https://www.sandbox.paypal.com.evil.test/")]
    [InlineData("http://www.sandbox.paypal.com/checkoutnow?token=1")]
    [InlineData("https://www.paypal.com/checkoutnow?token=1")]
    public async Task The_customer_is_only_sent_to_the_sandbox(string approvalUrl)
    {
        _payPal.AnswerNext("/orders", HttpStatusCode.Created,
            $$"""{"id":"5O1","status":"PAYER_ACTION_REQUIRED","links":[{"href":"{{approvalUrl}}","rel":"payer-action"}]}""");

        Assert.Equal(PaymentErrors.ProviderRejected, (await _gateway.StartAsync(Start)).Error);
    }

    [Fact]
    public async Task Every_request_goes_to_the_sandbox()
    {
        var order = await StartedAsync("APPROVED");
        await _gateway.CaptureAsync(order.Id);
        await _gateway.RefundAsync(RefundOf(order));

        Assert.All(_payPal.Requests, r => Assert.Equal("https://api-m.sandbox.paypal.com", r.Uri.GetLeftPart(UriPartial.Authority)));
    }

    // ---- What PayPal says about a purchase ----

    [Theory]
    [InlineData("CREATED", ProviderPaymentStatus.NotPaid)]
    [InlineData("SAVED", ProviderPaymentStatus.NotPaid)]
    [InlineData("PAYER_ACTION_REQUIRED", ProviderPaymentStatus.NotPaid)]
    [InlineData("VOIDED", ProviderPaymentStatus.NotPaid)]
    [InlineData("APPROVED", ProviderPaymentStatus.Approved)]
    public async Task An_order_without_money(string status, ProviderPaymentStatus expected)
    {
        var order = await StartedAsync(status);

        Assert.Equal(expected, (await _gateway.GetAsync(order.Id)).Value.Status);
    }

    [Theory]
    [InlineData("COMPLETED", ProviderPaymentStatus.Completed)]
    [InlineData("PARTIALLY_REFUNDED", ProviderPaymentStatus.Completed)]
    [InlineData("PENDING", ProviderPaymentStatus.Pending)]
    [InlineData("DECLINED", ProviderPaymentStatus.Declined)]
    [InlineData("FAILED", ProviderPaymentStatus.Declined)]
    [InlineData("REFUNDED", ProviderPaymentStatus.NotPaid)]
    public async Task A_finished_order_is_only_as_good_as_its_money(string captureStatus, ProviderPaymentStatus expected)
    {
        // PayPal calls the order COMPLETED even when the money is still checked or was declined.
        var order = await StartedAsync("COMPLETED");
        order.CaptureStatus = captureStatus;

        Assert.Equal(expected, (await _gateway.GetAsync(order.Id)).Value.Status);
    }

    [Theory]
    [InlineData("SOMETHING_NEW", "COMPLETED")]
    [InlineData("COMPLETED", "SOMETHING_NEW")]
    public async Task A_state_we_do_not_know_is_not_guessed(string status, string captureStatus)
    {
        var order = await StartedAsync(status);
        order.CaptureStatus = captureStatus;

        Assert.Equal(PaymentErrors.ProviderRejected, (await _gateway.GetAsync(order.Id)).Error);
    }

    [Fact]
    public async Task A_purchase_PayPal_forgot_was_not_paid() =>
        Assert.Equal(ProviderPaymentStatus.NotPaid, (await _gateway.GetAsync("UNKNOWN")).Value.Status);

    // ---- Capture ----

    [Fact]
    public async Task Capturing_takes_the_money_and_reports_what_was_really_taken()
    {
        var order = await StartedAsync("APPROVED");

        var captured = await _gateway.CaptureAsync(order.Id);

        Assert.Equal(new ProviderPayment(ProviderPaymentStatus.Completed, order.CaptureId, 1234.50m, "USD"), captured.Value);
        Assert.Equal($"capture-{order.Id}", Assert.Single(_payPal.RequestsTo("/capture")).RequestId);
    }

    [Fact]
    public async Task Capturing_again_finds_the_same_money()
    {
        var order = await StartedAsync("APPROVED");
        var first = await _gateway.CaptureAsync(order.Id);

        Assert.Equal(first.Value, (await _gateway.CaptureAsync(order.Id)).Value);
    }

    [Theory]
    [InlineData("ORDER_NOT_APPROVED")]
    [InlineData("INSTRUMENT_DECLINED")]
    [InlineData("PAYER_ACTION_REQUIRED")]
    public async Task A_refused_capture_took_nothing(string issue)
    {
        var order = await StartedAsync("APPROVED");
        _payPal.AnswerNext("/capture", HttpStatusCode.UnprocessableEntity, FakePayPal.Problem("UNPROCESSABLE_ENTITY", issue));

        Assert.Equal(ProviderPaymentStatus.NotPaid, (await _gateway.CaptureAsync(order.Id)).Value.Status);
    }

    [Fact]
    public async Task A_capture_PayPal_accepted_but_did_not_finish_is_pending_not_unpaid()
    {
        var order = await StartedAsync("APPROVED");
        _payPal.AnswerNext("/capture", HttpStatusCode.Accepted, $$"""{"id":"{{order.Id}}","status":"APPROVED"}""");

        Assert.Equal(ProviderPaymentStatus.Pending, (await _gateway.CaptureAsync(order.Id)).Value.Status);
    }

    // ---- By card ----

    private async Task<FakePayPalOrder> StartedCardAsync() => _payPal.Order((await _gateway.StartCardAsync(Start, attempt: 1)).Value);

    [Fact]
    public async Task Starting_by_card_asks_for_3D_Secure_and_tells_nothing_about_the_customer()
    {
        await _gateway.StartCardAsync(Start, attempt: 1);

        var request = Assert.Single(_payPal.RequestsTo("/orders"));
        Assert.Equal($"{Start.PaymentId:N}-card-1", request.RequestId);
        var expected = JsonNode.Parse($$"""
            {
              "intent": "CAPTURE",
              "purchase_units": [{
                "custom_id": "{{Start.PaymentId:N}}",
                "description": "Order 2026-001000",
                "amount": { "currency_code": "USD", "value": "1234.50" }
              }],
              "payment_source": { "card": {
                "attributes": { "verification": { "method": "SCA_ALWAYS" } },
                "experience_context": {
                  "shipping_preference": "NO_SHIPPING",
                  "return_url": "https://shop.test/return?id=1",
                  "cancel_url": "https://shop.test/cancel?id=1"
                }
              } }
            }
            """);
        Assert.True(JsonNode.DeepEquals(expected, JsonNode.Parse(request.Body)), request.Body);
    }

    [Fact]
    public async Task Each_card_after_a_declined_one_gets_a_purchase_of_its_own()
    {
        var first = await _gateway.StartCardAsync(Start, attempt: 1);

        Assert.Equal(first.Value, (await _gateway.StartCardAsync(Start, attempt: 1)).Value);
        Assert.NotEqual(first.Value, (await _gateway.StartCardAsync(Start, attempt: 2)).Value);
    }

    /// <summary>PayPal's table "recommended action", and what is not in it.</summary>
    [Theory]
    [InlineData("POSSIBLE", "Y", "Y", true)]
    [InlineData("POSSIBLE", "Y", "A", true)]
    [InlineData("NO", "N", null, true)]
    [InlineData("NO", "U", null, true)]
    [InlineData("NO", "B", null, true)]
    [InlineData("NO", "Y", "N", false)]
    [InlineData("NO", "Y", "R", false)]
    [InlineData("NO", "Y", "U", false)]
    [InlineData("NO", "Y", null, false)]
    [InlineData("UNKNOWN", "Y", "U", false)]
    [InlineData("UNKNOWN", "Y", "C", false)]
    [InlineData("UNKNOWN", "U", null, false)]
    [InlineData("UNKNOWN", null, null, false)]
    [InlineData(null, null, null, false)]
    [InlineData("POSSIBLE", "Y", "N", false)]
    [InlineData("SOMETHING_NEW", "Y", "Y", false)]
    public async Task A_card_is_charged_only_when_3D_Secure_allows_it(string? liability, string? enrollment, string? authentication, bool allowed)
    {
        // PayPal would take the money every time, and calls the order CREATED every time.
        var order = await StartedCardAsync();
        order.TypeCard(liability, enrollment, authentication);

        Assert.Equal(allowed ? ProviderPaymentStatus.Approved : ProviderPaymentStatus.NotPaid, (await _gateway.GetAsync(order.Id)).Value.Status);
    }

    [Fact]
    public async Task A_card_PayPal_calls_approved_still_needs_3D_Secure()
    {
        var order = await StartedCardAsync();
        Assert.Equal(ProviderPaymentStatus.NotPaid, (await _gateway.GetAsync(order.Id)).Value.Status);

        order.Status = "APPROVED";

        Assert.Equal(ProviderPaymentStatus.NotPaid, (await _gateway.GetAsync(order.Id)).Value.Status);
    }

    [Fact]
    public async Task A_confirmed_card_is_charged()
    {
        var order = await StartedCardAsync();
        order.TypeCard("POSSIBLE", "Y", "Y");

        var captured = await _gateway.CaptureAsync(order.Id);

        Assert.Equal(new ProviderPayment(ProviderPaymentStatus.Completed, order.CaptureId, 1234.50m, "USD"), captured.Value);
    }

    [Fact]
    public async Task A_declined_card_stays_declined_although_the_purchase_looks_confirmed()
    {
        var order = await StartedCardAsync();
        order.TypeCard("POSSIBLE", "Y", "Y");
        order.CaptureStatus = "DECLINED";

        Assert.Equal(ProviderPaymentStatus.Declined, (await _gateway.CaptureAsync(order.Id)).Value.Status);

        // Read as "approved", the background work would ask the bank again and again.
        Assert.Equal("CREATED", order.Status);
        Assert.Equal(ProviderPaymentStatus.Declined, (await _gateway.GetAsync(order.Id)).Value.Status);
    }

    // ---- Refund ----

    [Theory]
    [InlineData("COMPLETED", RefundOutcome.Refunded)]
    [InlineData("PENDING", RefundOutcome.Pending)]
    [InlineData("FAILED", RefundOutcome.Refused)]
    [InlineData("CANCELLED", RefundOutcome.Refused)]
    public async Task A_refund_sends_back_what_was_paid(string status, RefundOutcome expected)
    {
        var order = await StartedAsync("COMPLETED");
        order.RefundStatus = status;

        Assert.Equal(expected, (await _gateway.RefundAsync(RefundOf(order))).Value);

        Assert.Equal([1234.5m], order.Refunds);
        Assert.Equal($"refund-{Start.PaymentId:N}", Assert.Single(_payPal.RequestsTo("/refund")).RequestId);
    }

    [Fact]
    public async Task Money_that_is_already_back_is_not_sent_again()
    {
        // PayPal remembers a request id only for hours; a refund may be repeated days later.
        var order = await StartedAsync("COMPLETED");
        await _gateway.RefundAsync(RefundOf(order));

        Assert.Equal(RefundOutcome.Refunded, (await _gateway.RefundAsync(RefundOf(order))).Value);
        Assert.Single(order.Refunds);
    }

    [Fact]
    public async Task A_refund_PayPal_does_not_allow_needs_a_person()
    {
        var order = await StartedAsync("COMPLETED");
        _payPal.AnswerNext("/refund", HttpStatusCode.UnprocessableEntity, FakePayPal.Problem("UNPROCESSABLE_ENTITY", "REFUND_AMOUNT_EXCEEDED"));

        Assert.Equal(RefundOutcome.Refused, (await _gateway.RefundAsync(RefundOf(order))).Value);
        Assert.Contains(_logs.Entries, e => e.Message.Contains("REFUND_AMOUNT_EXCEEDED", StringComparison.Ordinal));
    }

    // ---- No answer, or one that does not help ----

    public static TheoryData<string> Outages => ["500", "503", "429", "timeout", "network"];

    [Theory]
    [MemberData(nameof(Outages))]
    public async Task Without_an_answer_nothing_is_concluded(string outage)
    {
        var order = await StartedAsync("APPROVED");
        foreach (var (path, call) in Calls(order))
        {
            _payPal.AnswerNext(path, outage switch
            {
                "timeout" => async ct =>
                {
                    await Task.Delay(Timeout.Infinite, ct);
                    throw new InvalidOperationException("Never reached.");
                },
                "network" => _ => throw new HttpRequestException("Connection refused."),
                _ => _ => Task.FromResult(new HttpResponseMessage((HttpStatusCode)int.Parse(outage, System.Globalization.CultureInfo.InvariantCulture))),
            });

            Assert.Equal(PaymentErrors.ProviderUnavailable, await call());
        }
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, "<html>Maintenance</html>")]
    [InlineData(HttpStatusCode.OK, "{}")]
    [InlineData(HttpStatusCode.BadRequest, "{}")]
    [InlineData(HttpStatusCode.Forbidden, "")]
    [InlineData(HttpStatusCode.Conflict, "{}")]
    [InlineData(HttpStatusCode.Redirect, "")]
    public async Task A_strange_answer_is_about_this_payment_only(HttpStatusCode status, string body)
    {
        var order = await StartedAsync("APPROVED");
        foreach (var (path, call) in Calls(order))
        {
            _payPal.AnswerNext(path, status, body);

            Assert.Equal(PaymentErrors.ProviderRejected, await call());
        }
    }

    private (string Path, Func<Task<Error>> Call)[] Calls(FakePayPalOrder order) =>
    [
        ("/orders", async () => (await _gateway.StartAsync(Start)).Error),
        ("/orders", async () => (await _gateway.StartCardAsync(Start, attempt: 1)).Error),
        ("/orders/", async () => (await _gateway.GetAsync(order.Id)).Error),
        ("/capture", async () => (await _gateway.CaptureAsync(order.Id)).Error),
        ("/captures/", async () => (await _gateway.RefundAsync(RefundOf(order))).Error),
    ];

    [Fact]
    public async Task A_caller_who_gives_up_is_not_an_outage()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _gateway.GetAsync("5O1", cancelled.Token));
    }

    // ---- The access token ----

    [Fact]
    public async Task One_token_serves_many_requests_at_once()
    {
        await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => _gateway.GetAsync("5O1")));

        Assert.Single(_payPal.IssuedTokens);
    }

    [Fact]
    public async Task A_token_is_renewed_before_it_runs_out()
    {
        await _gateway.GetAsync("5O1");
        _clock.Now += TimeSpan.FromSeconds(_payPal.TokenLifetimeSeconds - 30);

        await _gateway.GetAsync("5O1");

        Assert.Equal(2, _payPal.IssuedTokens.Count);
    }

    [Fact]
    public async Task A_token_that_stops_working_early_is_replaced_and_the_request_repeated()
    {
        var order = await StartedAsync("APPROVED");
        _payPal.RevokeTokens();

        Assert.Equal(ProviderPaymentStatus.Approved, (await _gateway.GetAsync(order.Id)).Value.Status);
        Assert.Equal(2, _payPal.IssuedTokens.Count);
    }

    [Fact]
    public async Task Wrong_keys_raise_an_alarm_that_does_not_show_them()
    {
        const string wrong = "wrong-secret-value";
        await using var services = Build(_payPal.ClientId, wrong);

        var answer = await services.GetRequiredService<IPaymentGateway>().GetAsync("5O1");

        Assert.Equal(PaymentErrors.ProviderUnavailable, answer.Error);
        Assert.Contains(_logs.Entries, e => e.Level == LogLevel.Error && e.Message.Contains("PayPalUs", StringComparison.Ordinal));
        AssertNotLogged(wrong, _payPal.ClientId);
    }

    // ---- Secrets ----

    [Fact]
    public async Task No_key_token_approval_link_or_payer_is_logged_even_at_the_lowest_level()
    {
        var order = await StartedAsync("APPROVED");
        await _gateway.GetAsync(order.Id);
        await _gateway.CaptureAsync(order.Id);
        await _gateway.RefundAsync(RefundOf(order));
        _payPal.AnswerNext("/capture", HttpStatusCode.UnprocessableEntity, FakePayPal.Problem("UNPROCESSABLE_ENTITY", "INSTRUMENT_DECLINED"));
        await _gateway.CaptureAsync(order.Id);
        _payPal.AnswerNext("/orders/", HttpStatusCode.OK, "not json");
        await _gateway.GetAsync(order.Id);
        var card = await StartedCardAsync();
        card.TypeCard("NO", "Y", "N");
        await _gateway.GetAsync(card.Id);

        Assert.NotEmpty(_logs.Entries); // else this test proves nothing
        AssertNotLogged([_payPal.ClientId, _payPal.ClientSecret, order.ApprovalUrl, FakePayPal.PayerEmail, FakePayPalOrder.CardDigits, .. _payPal.IssuedTokens]);
    }

    private void AssertNotLogged(params string[] secrets)
    {
        foreach (var entry in _logs.Entries)
            Assert.All(secrets, s => Assert.DoesNotContain(s, $"{entry.Message} {entry.Exception}", StringComparison.Ordinal));
    }

    // ---- Configuration ----

    [Fact]
    public void Without_keys_online_payment_is_not_offered()
    {
        using var services = Build(null, null);

        Assert.False(services.GetRequiredService<IPaymentGateway>().IsEnabled);
        Assert.True(_gateway.IsEnabled);
        Assert.Equal("PayPal", _gateway.Provider);
        Assert.Null(services.GetRequiredService<IPaymentGateway>().CardFields);
        Assert.Equal(new CardFields(new Uri("https://www.sandbox.paypal.com/web-sdk/v6/core"), _payPal.ClientId), _gateway.CardFields);
    }

    [Theory]
    [InlineData("only-the-id", null)]
    [InlineData(null, "only-the-secret")]
    public void Half_the_keys_is_a_mistake_and_the_message_does_not_show_them(string? clientId, string? clientSecret)
    {
        using var services = Build(clientId, clientSecret);

        var error = Assert.Throws<OptionsValidationException>(() => services.GetRequiredService<IOptions<PayPalOptions>>().Value);

        Assert.Contains("PayPalUs:ClientSecret", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("only-the", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("00:00:00", false)]
    [InlineData("00:30:00", true)]
    [InlineData("03:00:00", false)] // PayPal gives three hours to take the money
    public void The_hold_time_must_fit_PayPals_three_hours(string holdTime, bool valid)
    {
        using var services = Build(null, null, holdTime);
        var options = services.GetRequiredService<IOptions<PaymentOptions>>();

        if (valid)
            Assert.Equal(options.Value.HoldTime, services.GetRequiredService<PaymentSettings>().HoldTime);
        else
            Assert.Throws<OptionsValidationException>(() => options.Value);
    }

    private sealed class MovableClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 23, 12, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
