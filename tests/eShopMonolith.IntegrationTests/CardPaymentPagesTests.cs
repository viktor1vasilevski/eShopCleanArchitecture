using System.Net;
using System.Net.Http.Json;
using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Responses.Payment;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Enums;
using eShopMonolith.Infrastructure.Context;
using eShopMonolith.IntegrationTests.Infrastructure;
using eShopMonolith.Web.Security;
using Microsoft.EntityFrameworkCore;

namespace eShopMonolith.IntegrationTests;

/// <summary>Paying by card as the page and its script see it. The rules behind it: <see cref="PaymentFlowTests"/>.</summary>
[Collection(WebAppCollection.Name)]
public sealed class CardPaymentPagesTests(EShopWebApplicationFactory factory)
{
    private const string PayByCard = "Pay by card";

    /// <summary>What the page's script gets.</summary>
    private sealed record Answer(string? Reference, string? Next, string? Message);

    private async Task<(TestCustomer Customer, Order Order)> OrderedAsync(bool byCard = true)
    {
        var customer = await factory.RegisterCustomerAsync();
        await customer.AddToBasketAsync(await factory.CreateProductAsync(await factory.CreateCategoryAsync(), price: 30m, stock: 5), quantity: 2);
        Assert.Equal(HttpStatusCode.Redirect, (await customer.CheckoutAsync(PaymentMethod.Online, byCard)).StatusCode);
        return (customer, await OrderOfAsync(customer));
    }

    private Task<Order> OrderOfAsync(TestCustomer customer) => factory.WithServiceAsync<AppDbContext, Order>(async db =>
    {
        var userId = await db.Users.Where(u => u.Email == customer.Email).Select(u => u.Id).SingleAsync();
        return await db.Set<Order>().AsNoTracking().Include(o => o.Payment).SingleAsync(o => o.Customer!.UserId == userId);
    });

    private static string CardPageOf(Order order) => $"/Payments/Card/{order.Id}";

    private static string OrderPageOf(Order order) => $"/Orders/Details/{order.Id}";

    private static async Task<string> PageAsync(HttpClient client, string path)
    {
        var response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
    }

    private static Task<HttpResponseMessage> PostAsync(TestCustomer customer, string action, Order order) =>
        customer.Client.SubmitFormAsync("/Profile", $"/Payments/{action}/{order.Id}", new Dictionary<string, string>());

    private static async Task<Answer> AskAsync(TestCustomer customer, string action, Order order)
    {
        var response = await PostAsync(customer, action, order);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<Answer>())!;
    }

    private async Task<FakePurchase> StartAsync(TestCustomer customer, Order order) =>
        factory.Bank.FindPurchase((await AskAsync(customer, "StartCard", order)).Reference!)!;

    private static async Task<string> PolicyOfAsync(HttpClient client, string path) =>
        string.Join(", ", (await client.GetAsync(path)).Headers.GetValues("Content-Security-Policy"));

    // ---- The way to the page ----

    [Fact]
    public async Task Checkout_offers_a_card_and_leads_to_a_page_for_it()
    {
        var customer = await factory.RegisterCustomerAsync();
        await customer.AddToBasketAsync(await factory.CreateProductAsync(await factory.CreateCategoryAsync()));
        var checkout = await PageAsync(customer.Client, "/Checkout");
        Assert.Contains(PayByCard, checkout, StringComparison.Ordinal);
        Assert.Contains("formaction=\"/Checkout?PaymentChannel=Card\"", checkout, StringComparison.Ordinal);

        var response = await customer.CheckoutAsync(PaymentMethod.Online, byCard: true);

        var order = await OrderOfAsync(customer);
        Assert.Equal(CardPageOf(order), response.Headers.Location!.OriginalString);
        Assert.Equal((OrderStatus.AwaitingPayment, PaymentChannel.Card), (order.Status, order.Payment!.Channel));
    }

    [Fact]
    public async Task An_order_by_card_leads_back_to_the_card_page_and_not_to_the_bank()
    {
        var (customer, order) = await OrderedAsync();

        var page = await PageAsync(customer.Client, OrderPageOf(order));

        Assert.Contains($"href=\"{CardPageOf(order)}\"", page, StringComparison.Ordinal);
        Assert.DoesNotContain("Pay with Bank", page, StringComparison.Ordinal);
        Assert.Contains("Not paid yet (card, Bank)", page, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_page_shows_the_amount_but_no_address()
    {
        var (customer, order) = await OrderedAsync();

        var page = await PageAsync(customer.Client, CardPageOf(order));

        Assert.Contains(order.Number, page, StringComparison.Ordinal);
        Assert.Contains("Pay $60.00", page, StringComparison.Ordinal);
        Assert.Contains("src=\"https://bank.test/sdk.js\"", page, StringComparison.Ordinal);
        Assert.Contains("data-client-id=\"public-client-id\"", page, StringComparison.Ordinal);
        Assert.DoesNotContain("Main street 1", page, StringComparison.Ordinal);
        // The provider's script could read the conversation.
        Assert.DoesNotContain("id=\"assistant\"", page, StringComparison.Ordinal);
        // Looking at the page starts nothing.
        Assert.Null((await OrderOfAsync(customer)).Payment!.ProviderReference);
    }

    [Fact]
    public async Task Only_the_card_page_runs_the_banks_script()
    {
        var (customer, order) = await OrderedAsync();
        await customer.AddToBasketAsync(await factory.CreateProductAsync(await factory.CreateCategoryAsync()));
        var widened = SecurityHeaders.ContentSecurityPolicy
            .Replace("script-src 'self';", "script-src 'self' https://bank.test;", StringComparison.Ordinal)
            .Replace("connect-src 'self';", "connect-src 'self' https://bank.test;", StringComparison.Ordinal)
            + "; frame-src https://bank.test";

        Assert.Equal(widened, await PolicyOfAsync(customer.Client, CardPageOf(order)));
        Assert.Equal(SecurityHeaders.ContentSecurityPolicy, await PolicyOfAsync(customer.Client, OrderPageOf(order)));
        Assert.DoesNotContain("frame-src", await PolicyOfAsync(customer.Client, "/Checkout"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task There_is_no_card_page_when_there_is_nothing_to_pay_by_card()
    {
        var (other, atBank) = await OrderedAsync(byCard: false);
        Assert.Equal(OrderPageOf(atBank), (await other.Client.GetAsync(CardPageOf(atBank))).Headers.Location!.OriginalString);

        var (customer, order) = await OrderedAsync();
        await customer.Client.SubmitFormAsync(OrderPageOf(order), $"/Orders/Cancel/{order.Id}", new Dictionary<string, string>());
        Assert.Equal(OrderPageOf(order), (await customer.Client.GetAsync(CardPageOf(order))).Headers.Location!.OriginalString);
    }

    // ---- What the script asks ----

    [Fact]
    public async Task A_confirmed_card_pays_the_order()
    {
        var (customer, order) = await OrderedAsync();
        var purchase = await StartAsync(customer, order);
        purchase.Approve();

        var answer = await AskAsync(customer, "ConfirmCard", order);

        Assert.Equal(new Answer(null, OrderPageOf(order), null), answer);
        var page = await PageAsync(customer.Client, OrderPageOf(order));
        Assert.Contains("Your payment arrived", page, StringComparison.Ordinal);
        Assert.Contains("Paid by card (Bank)", page, StringComparison.Ordinal);
        Assert.DoesNotContain(PayByCard, page, StringComparison.Ordinal);
        Assert.Equal((1, 60m), (purchase.Captures, purchase.Amount));
    }

    [Fact]
    public async Task After_a_declined_card_the_same_page_takes_another()
    {
        var (customer, order) = await OrderedAsync();
        var first = await StartAsync(customer, order);
        first.CaptureResult = ProviderPaymentStatus.Declined;
        first.Approve();
        Assert.Equal(new Answer(null, null, PaymentErrors.CardDeclined.Message), await AskAsync(customer, "ConfirmCard", order));

        var second = await StartAsync(customer, order);
        second.Approve();

        Assert.NotEqual(first.Reference, second.Reference);
        Assert.Equal(OrderPageOf(order), (await AskAsync(customer, "ConfirmCard", order)).Next);
        Assert.Equal((0, 1), (first.Captures, second.Captures));
    }

    [Fact]
    public async Task A_card_that_was_not_confirmed_can_be_tried_again()
    {
        var (customer, order) = await OrderedAsync();
        var purchase = await StartAsync(customer, order);

        Assert.Equal(new Answer(null, null, PaymentErrors.CardNotConfirmed.Message), await AskAsync(customer, "ConfirmCard", order));
        Assert.Equal(purchase.Reference, (await StartAsync(customer, order)).Reference);
    }

    [Fact]
    public async Task After_five_declined_cards_the_order_takes_no_more()
    {
        var (customer, order) = await OrderedAsync();
        var last = new Answer(null, null, null);
        for (var card = 1; card <= Payment.MaxDeclinedCards; card++)
        {
            var purchase = await StartAsync(customer, order);
            purchase.CaptureResult = ProviderPaymentStatus.Declined;
            purchase.Approve();
            last = await AskAsync(customer, "ConfirmCard", order);
        }

        Assert.Equal(OrderPageOf(order), last.Next);
        await PageAsync(customer.Client, OrderPageOf(order)); // shows the message, once
        var page = await PageAsync(customer.Client, OrderPageOf(order));
        Assert.Contains(PaymentErrors.TooManyDeclinedCards.Message, page, StringComparison.Ordinal);
        Assert.DoesNotContain(PayByCard, page, StringComparison.Ordinal);
        Assert.Contains("Cancel order", page, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Redirect, (await customer.Client.GetAsync(CardPageOf(order))).StatusCode);
        Assert.Equal(new Answer(null, OrderPageOf(order), null), await AskAsync(customer, "StartCard", order));

        using var admin = await factory.CreateAdminClientAsync();
        Assert.Contains("5 declined cards", await PageAsync(admin, $"/Admin{OrderPageOf(order)}"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_card_confirmed_before_the_browser_closed_is_charged_instead_of_asking_for_another()
    {
        var (customer, order) = await OrderedAsync();
        var purchase = await StartAsync(customer, order);
        purchase.Approve();

        Assert.Equal(new Answer(null, OrderPageOf(order), null), await AskAsync(customer, "StartCard", order));

        Assert.Equal(1, purchase.Captures);
        Assert.Equal(OrderStatus.Placed, (await OrderOfAsync(customer)).Status);
    }

    [Fact]
    public async Task When_the_bank_does_not_answer_the_page_stays()
    {
        var (customer, order) = await OrderedAsync();
        var purchase = await StartAsync(customer, order);
        purchase.Error = PaymentErrors.ProviderUnavailable;

        var silence = new Answer(null, null, PaymentErrors.ProviderUnavailable.Message);
        Assert.Equal(silence, await AskAsync(customer, "ConfirmCard", order));
        Assert.Equal(silence, await AskAsync(customer, "StartCard", order));
    }

    [Fact]
    public async Task Somebody_elses_card_payment_does_not_exist()
    {
        var (customer, order) = await OrderedAsync();
        var purchase = await StartAsync(customer, order);
        purchase.Approve();
        var stranger = await factory.RegisterCustomerAsync();

        Assert.Equal(HttpStatusCode.NotFound, (await stranger.Client.GetAsync(CardPageOf(order))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PostAsync(stranger, "StartCard", order)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PostAsync(stranger, "ConfirmCard", order)).StatusCode);
        Assert.Equal(0, purchase.Captures);
    }

    [Theory]
    [InlineData("StartCard")]
    [InlineData("ConfirmCard")]
    public async Task Another_site_cannot_ask_in_the_customers_name(string action)
    {
        var (customer, order) = await OrderedAsync();

        var response = await customer.Client.PostAsync($"/Payments/{action}/{order.Id}", content: null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task The_number_of_cards_to_try_in_a_minute_is_limited()
    {
        var (customer, order) = await OrderedAsync();
        await using var strict = factory.WithWebHostBuilder(b => b.UseSetting("RateLimiting:OrderPermitLimit", "1"));
        using var client = strict.CreateClient(new() { AllowAutoRedirect = false, BaseAddress = EShopWebApplicationFactory.BaseAddress });
        await client.LoginAsync(customer.Email, customer.Password);
        Task<HttpResponseMessage> StartCardAsync() =>
            client.SubmitFormAsync("/Profile", $"/Payments/StartCard/{order.Id}", new Dictionary<string, string>());

        Assert.Equal(HttpStatusCode.OK, (await StartCardAsync()).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await StartCardAsync()).StatusCode);
    }
}