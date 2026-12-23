using System.Net;
using System.Text;
using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Messaging;
using eShopMonolith.Application.Requests.Payment;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Enums;
using eShopMonolith.Infrastructure.Extensions;
using eShopMonolith.IntegrationTests.Infrastructure;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;

namespace eShopMonolith.IntegrationTests;

/// <summary>The public address where PayPal tells the shop about a payment, over HTTP and with the real database.</summary>
[Collection(WebAppCollection.Name)]
public sealed class PayPalWebhookTests(EShopWebApplicationFactory factory)
{
    private const string Approved = "CHECKOUT.ORDER.APPROVED";
    private const string Captured = "PAYMENT.CAPTURE.COMPLETED";
    private const int MaxBytes = 64 * 1024;

    /// <summary>A program reads the answer: no page, no cookie.</summary>
    private static async Task AssertBareAsync(HttpStatusCode expected, HttpResponseMessage response)
    {
        Assert.Equal(expected, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync());
        Assert.False(response.Headers.Contains("Set-Cookie"));
    }

    private async Task<List<OrderEventType>> EmailsOfAsync(Guid orderId)
    {
        var payloads = await factory.WithServiceAsync<IRepository<OutboxMessage>, IReadOnlyList<string>>(r =>
            r.GetAsync(m => m.Payload, filter: m => m.Type == OrderEventMessage.MessageType));
        return [.. payloads.Select(OrderEventMessage.Deserialize).Where(m => m.OrderId == orderId).Select(m => m.Type)];
    }

    private async Task AssertPaidOnceAsync(PayPalShop shop, PayPalPurchase purchase)
    {
        var payment = await shop.PaymentOfAsync(purchase.OrderId);
        Assert.Equal((PaymentStatus.Completed, purchase.AtPayPal.CaptureId), (payment.Status, payment.CaptureReference));
        Assert.Equal([OrderEventType.Placed], await EmailsOfAsync(purchase.OrderId));
        Assert.Single(shop.PayPal.RequestsTo("/capture"));
    }

    private static PaymentNotification Invented(PaymentNotification message) =>
        message with { Body = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(message.Body.Span).Replace("WH-1", "WH-2", StringComparison.Ordinal)) };

    /// <summary>Genuine, of no interest to the shop, and exactly this long.</summary>
    private static PaymentNotification MessageOf(int bytes, FakePayPal payPal)
    {
        const string start = """{"event_type":"OTHER","x":""";
        return payPal.Sign($"{start}\"{new string('x', bytes - start.Length - 3)}\"}}");
    }

    // ---- The payment ----

    [Fact]
    public async Task A_message_places_the_order_of_a_customer_who_never_came_back()
    {
        await using var shop = new PayPalShop(factory);
        var purchase = await shop.ApprovedAsync();

        await AssertBareAsync(HttpStatusCode.OK, await shop.PostAsync(shop.PayPal.Message(Approved, purchase.AtPayPal)));

        await AssertPaidOnceAsync(shop, purchase);
    }

    [Fact]
    public async Task A_message_about_money_that_took_longer_places_the_order()
    {
        await using var shop = new PayPalShop(factory);
        var purchase = await shop.ApprovedAsync();
        purchase.AtPayPal.CaptureStatus = "PENDING";
        var confirmed = await shop.WithAsync<IPaymentService, Result>(s => s.ConfirmAsync(purchase.UserId, purchase.OrderId));
        Assert.Equal(PaymentErrors.Pending, confirmed.Error);
        purchase.AtPayPal.CaptureStatus = "COMPLETED";

        await AssertBareAsync(HttpStatusCode.OK, await shop.PostAsync(shop.PayPal.Message(Captured, purchase.AtPayPal)));

        await AssertPaidOnceAsync(shop, purchase);
    }

    [Fact]
    public async Task The_same_message_again_changes_nothing()
    {
        await using var shop = new PayPalShop(factory);
        var purchase = await shop.ApprovedAsync();
        var message = shop.PayPal.Message(Approved, purchase.AtPayPal);

        await AssertBareAsync(HttpStatusCode.OK, await shop.PostAsync(message));
        await AssertBareAsync(HttpStatusCode.OK, await shop.PostAsync(message));

        await AssertPaidOnceAsync(shop, purchase);
    }

    [Fact]
    public async Task A_message_while_the_customer_comes_back_places_the_order_once()
    {
        await using var shop = new PayPalShop(factory);
        var purchase = await shop.ApprovedAsync();
        HttpResponseMessage? answer = null;
        var fault = factory.DatabaseFaults.RunBeforeUpdateOf("Payments", async () =>
            answer = await shop.PostAsync(shop.PayPal.Message(Approved, purchase.AtPayPal)));

        var confirmed = await shop.WithAsync<IPaymentService, Result>(s => s.ConfirmAsync(purchase.UserId, purchase.OrderId));

        Assert.True(fault.Fired);
        Assert.True(confirmed.IsSuccess, confirmed.IsFailure ? confirmed.Error.Message : null);
        await AssertBareAsync(HttpStatusCode.OK, answer!);
        await AssertPaidOnceAsync(shop, purchase);
    }

    [Fact]
    public async Task A_payment_the_shop_does_not_know_is_not_an_error()
    {
        await using var shop = new PayPalShop(factory);
        var elsewhere = new FakePayPalOrder($"{Guid.NewGuid():N}"[..17].ToUpperInvariant(), "60.00", "USD");

        await AssertBareAsync(HttpStatusCode.OK, await shop.PostAsync(shop.PayPal.Message(Approved, elsewhere)));

        Assert.Contains(factory.Logs.Entries, e => e.Level == LogLevel.Information && e.Message.Contains(elsewhere.Id, StringComparison.Ordinal));
    }

    // ---- When something does not answer ----

    [Fact]
    public async Task While_PayPal_is_silent_the_shop_asks_for_the_message_again()
    {
        await using var shop = new PayPalShop(factory);
        var purchase = await shop.ApprovedAsync();
        var message = shop.PayPal.Message(Approved, purchase.AtPayPal);
        shop.PayPal.AnswerNext("verify-webhook-signature", HttpStatusCode.InternalServerError);

        await AssertBareAsync(HttpStatusCode.ServiceUnavailable, await shop.PostAsync(message));
        Assert.Equal(PaymentStatus.Started, (await shop.PaymentOfAsync(purchase.OrderId)).Status);

        await AssertBareAsync(HttpStatusCode.OK, await shop.PostAsync(message));
        await AssertPaidOnceAsync(shop, purchase);
    }

    [Fact]
    public async Task Without_the_database_a_stranger_is_still_refused_and_PayPal_is_asked_to_come_back()
    {
        // The database refuses this password, so whoever asks it anything gets an error.
        var connection = new SqlConnectionStringBuilder(factory.ConnectionString) { Password = $"Wrong1!{Guid.NewGuid():N}" };
        await using var shop = new PayPalShop(factory, b => b.UseSetting(
            $"ConnectionStrings:{InfrastructureServiceCollectionExtensions.ConnectionStringName}", connection.ConnectionString));
        var message = shop.PayPal.Message(Approved, new FakePayPalOrder("5O190127TN364715T", "60.00", "USD"));

        await AssertBareAsync(HttpStatusCode.BadRequest, await shop.PostAsync(Invented(message)));
        Assert.DoesNotContain(factory.Logs.Entries, IsNotHandled);

        await AssertBareAsync(HttpStatusCode.ServiceUnavailable, await shop.PostAsync(message));
        var entry = Assert.Single(factory.Logs.Entries, IsNotHandled);
        Assert.Equal(LogLevel.Warning, entry.Level);

        static bool IsNotHandled(CapturedLog entry) =>
            entry.Category.EndsWith("PaymentWebhook", StringComparison.Ordinal) && entry.Exception is SqlException;
    }

    // ---- Strangers ----

    [Fact]
    public async Task An_invented_message_does_not_place_the_order()
    {
        await using var shop = new PayPalShop(factory);
        var purchase = await shop.ApprovedAsync();

        await AssertBareAsync(HttpStatusCode.BadRequest, await shop.PostAsync(Invented(shop.PayPal.Message(Approved, purchase.AtPayPal))));

        Assert.Equal(PaymentStatus.Started, (await shop.PaymentOfAsync(purchase.OrderId)).Status);
        Assert.Equal("APPROVED", purchase.AtPayPal.Status);
    }

    [Fact]
    public async Task Without_a_signature_nobody_is_asked()
    {
        await using var shop = new PayPalShop(factory);

        // The same request as the pipeline's smoke test.
        await AssertBareAsync(HttpStatusCode.BadRequest, await shop.PostAsync(new PaymentNotification(new Dictionary<string, string>(), "{}"u8.ToArray())));

        Assert.Empty(shop.PayPal.Requests);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)] // the sender does not say how long it is
    public async Task Too_large_a_message_is_not_read(bool saysItsLength)
    {
        await using var shop = new PayPalShop(factory);
        using var client = shop.CreateClient();

        using var largest = PayPalShop.ToRequest(MessageOf(MaxBytes, shop.PayPal));
        largest.Headers.TransferEncodingChunked = !saysItsLength;
        await AssertBareAsync(HttpStatusCode.OK, await client.SendAsync(largest));
        shop.PayPal.Requests.Clear();

        using var tooLarge = PayPalShop.ToRequest(MessageOf(MaxBytes + 1, shop.PayPal));
        tooLarge.Headers.TransferEncodingChunked = !saysItsLength;
        await AssertBareAsync(HttpStatusCode.RequestEntityTooLarge, await client.SendAsync(tooLarge));
        Assert.Empty(shop.PayPal.Requests);
    }

    [Fact]
    public async Task Too_many_messages_are_refused()
    {
        await using var shop = new PayPalShop(factory, b => b.UseSetting("RateLimiting:WebhookPermitLimit", "2"));
        var message = MessageOf(100, shop.PayPal);

        await AssertBareAsync(HttpStatusCode.OK, await shop.PostAsync(message));
        await AssertBareAsync(HttpStatusCode.OK, await shop.PostAsync(message));
        await AssertBareAsync(HttpStatusCode.TooManyRequests, await shop.PostAsync(message));
    }

    [Fact]
    public async Task A_browser_finds_no_page_there()
    {
        await using var shop = new PayPalShop(factory);
        using var client = shop.CreateClient();

        var response = await client.GetAsync(PayPalShop.WebhookPath);

        Assert.True(response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed, response.StatusCode.ToString());
        await AssertBareAsync(response.StatusCode, response);
    }

    [Fact]
    public async Task Without_a_webhook_id_the_address_does_not_exist()
    {
        await using var shop = new PayPalShop(factory, b => b.UseSetting("PayPalUs:WebhookId", ""));
        using var client = shop.CreateClient();

        await AssertBareAsync(HttpStatusCode.NotFound, await shop.PostAsync(MessageOf(100, shop.PayPal)));
        await AssertBareAsync(HttpStatusCode.NotFound, await client.GetAsync(PayPalShop.WebhookPath));

        Assert.Empty(shop.PayPal.Requests);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/")).StatusCode);
    }

    // ---- The log ----

    [Fact]
    public async Task Nothing_personal_and_no_key_is_logged()
    {
        await using var shop = new PayPalShop(factory);
        var purchase = await shop.ApprovedAsync();
        var message = shop.PayPal.Message(Approved, purchase.AtPayPal);
        Assert.Contains(FakePayPal.PayerEmail, Encoding.UTF8.GetString(message.Body.Span), StringComparison.Ordinal);

        await AssertBareAsync(HttpStatusCode.BadRequest, await shop.PostAsync(Invented(message)));
        await AssertBareAsync(HttpStatusCode.OK, await shop.PostAsync(message));

        string[] secrets =
        [
            FakePayPal.PayerEmail, shop.PayPal.ClientId, shop.PayPal.ClientSecret, message.Headers["Paypal-Transmission-Sig"],
            .. shop.PayPal.IssuedTokens,
        ];
        Assert.All(factory.Logs.Entries, e => Assert.All(secrets, s =>
            Assert.DoesNotContain(s, $"{e.Message} {e.Exception}", StringComparison.Ordinal)));
    }
}
