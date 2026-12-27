using System.Net;
using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Payment;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Enums;
using eShopMonolith.Infrastructure.Auditing;
using eShopMonolith.Infrastructure.Context;
using eShopMonolith.Infrastructure.Identity;
using eShopMonolith.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace eShopMonolith.IntegrationTests;

/// <summary>What a customer lives through in the shop with PayPal.</summary>
[Collection(WebAppCollection.Name)]
public sealed class PayPalShopTests(EShopWebApplicationFactory factory)
{
    private const string TestShop = "Test shop: use a PayPal sandbox account. No real money is charged.";

    private static async Task WaitForAsync(PayPalShop shop, HttpClient client, Guid orderId, PaymentStatus status)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(15);
        while ((await shop.PaymentOfAsync(orderId)).Status != status)
        {
            Assert.True(DateTime.UtcNow < deadline, $"The payment did not become {status}: {(await shop.PaymentOfAsync(orderId)).Status}.");
            // Somebody uses the shop: only then does the background work run.
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/ready")).StatusCode);
            await Task.Delay(200);
        }
    }

    private Task<int> MakeOverdueAsync(Guid orderId) => factory.WithServiceAsync<AppDbContext, int>(db =>
        db.Set<Order>().Where(o => o.Id == orderId).Select(o => o.Payment!)
            .ExecuteUpdateAsync(u => u.SetProperty(p => p.CreatedAtUtc, DateTime.UtcNow.AddHours(-2))));

    [Fact]
    public async Task Everybody_sees_that_PayPal_is_accepted_and_checkout_has_its_button()
    {
        await using var shop = new PayPalShop(factory);
        using var client = shop.CreateClient();
        Assert.Contains("alt=\"PayPal\"", await client.GetStringAsync("/"), StringComparison.Ordinal);

        var customer = await factory.RegisterCustomerAsync();
        await customer.AddToBasketAsync(await factory.CreateProductAsync(await factory.CreateCategoryAsync()));
        await client.LoginAsync(customer.Email, customer.Password);
        Assert.Contains("aria-label=\"Pay with PayPal\"", await client.GetStringAsync("/Checkout"), StringComparison.Ordinal);

        // Our own copies: the CSP allows no picture from PayPal's site.
        foreach (var file in new[] { "paypal-mark.svg", "paypal-wordmark.svg" })
            Assert.Equal("image/svg+xml", (await client.GetAsync($"/img/paypal/{file}")).Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Wherever_the_button_is_the_customer_reads_that_no_real_money_is_charged()
    {
        await using var shop = new PayPalShop(factory);
        using var client = shop.CreateClient();
        var purchase = await shop.ApprovedAsync();
        await purchase.Customer.AddToBasketAsync(await factory.CreateProductAsync(await factory.CreateCategoryAsync()));
        await client.LoginAsync(purchase.Customer.Email, purchase.Customer.Password);

        Assert.Contains(TestShop, await client.GetStringAsync("/Checkout"), StringComparison.Ordinal);
        Assert.Contains(TestShop, await client.GetStringAsync($"/Orders/Details/{purchase.OrderId}"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_card_page_shows_PayPal_who_the_shop_is_but_never_its_secret()
    {
        await using var shop = new PayPalShop(factory);
        using var client = shop.CreateClient();
        var purchase = await shop.CardPageAsync();
        await client.LoginAsync(purchase.Customer.Email, purchase.Customer.Password);

        var page = await client.GetStringAsync($"/Payments/Card/{purchase.OrderId}");

        Assert.Contains($"data-client-id=\"{shop.PayPal.ClientId}\"", page, StringComparison.Ordinal);
        Assert.Contains("Test shop: use a test card. No real money is charged.", page, StringComparison.Ordinal);
        Assert.All([shop.PayPal.ClientSecret, purchase.AtPayPal.Id, .. shop.PayPal.IssuedTokens],
            s => Assert.DoesNotContain(s, page, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_customer_pays_cancels_and_gets_the_money_back()
    {
        await using var shop = new PayPalShop(factory);
        var (_, userId, orderId, atPayPal) = await shop.ApprovedAsync();

        Assert.True((await shop.WithAsync<IPaymentService, Result>(s => s.ConfirmAsync(userId, orderId))).IsSuccess);
        var payment = await shop.PaymentOfAsync(orderId);
        Assert.Equal(("PayPal", PaymentStatus.Completed, atPayPal.CaptureId), (payment.Provider, payment.Status, payment.CaptureReference));

        Assert.True((await shop.WithAsync<IOrderService, Result>(s => s.CancelAsync(userId, orderId))).IsSuccess);
        Assert.Equal(PaymentStatus.Refunded, (await shop.PaymentOfAsync(orderId)).Status);
        Assert.Equal([60m], atPayPal.Refunds);

        // The activity page shows how the payment went, and never the address where it can be paid.
        var changes = (await factory.WithServiceAsync<AppDbContext, List<AuditEntry>>(db =>
                db.Set<AuditEntry>().AsNoTracking().Where(e => e.EntityId == payment.Id).ToListAsync()))
            .SelectMany(e => e.ReadChanges()).ToList();
        Assert.Contains(changes, c => (c.Property, c.From, c.To) == ("Status", "Started", "Completed"));
        Assert.Contains(changes, c => (c.Property, c.From, c.To) == ("Status", "RefundPending", "Refunded"));
        Assert.All(changes.Where(c => c.Property == nameof(Payment.ApprovalUrl)), c => Assert.Null(c.To));

        string[] secrets = [shop.PayPal.ClientId, shop.PayPal.ClientSecret, atPayPal.ApprovalUrl, FakePayPal.PayerEmail, .. shop.PayPal.IssuedTokens];
        Assert.All(factory.Logs.Entries, e => Assert.All(secrets, s =>
            Assert.DoesNotContain(s, $"{e.Message} {e.Exception}", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task A_customer_who_approved_and_closed_the_browser_still_gets_the_order()
    {
        await using var shop = new PayPalShop(factory);
        using var client = shop.CreateClient();
        var (_, _, orderId, atPayPal) = await shop.ApprovedAsync();
        await MakeOverdueAsync(orderId);

        await WaitForAsync(shop, client, orderId, PaymentStatus.Completed);

        Assert.Equal("COMPLETED", atPayPal.Status);
    }

    [Theory]
    [InlineData("page")]
    [InlineData("webhook")]
    [InlineData("background")]
    public async Task Nobody_takes_the_money_of_a_card_the_bank_did_not_confirm(string who)
    {
        await using var shop = new PayPalShop(factory);
        using var client = shop.CreateClient();
        var (_, userId, orderId, atPayPal) = await shop.CardPageAsync();
        atPayPal.TypeCard("NO", "Y", "N");

        switch (who)
        {
            case "page":
                Assert.Equal(PaymentErrors.NotPaid, (await shop.WithAsync<IPaymentService, Result>(s => s.ConfirmAsync(userId, orderId))).Error);
                break;
            case "webhook":
                Assert.Equal(HttpStatusCode.OK, (await shop.PostAsync(shop.PayPal.Message("CHECKOUT.ORDER.APPROVED", atPayPal))).StatusCode);
                break;
            default:
                await MakeOverdueAsync(orderId);
                await WaitForAsync(shop, client, orderId, PaymentStatus.Expired);
                break;
        }

        Assert.Equal(0, atPayPal.Captures);
    }

    [Fact]
    public async Task After_a_declined_card_another_one_pays_and_the_money_can_go_back()
    {
        await using var shop = new PayPalShop(factory);
        var (_, userId, orderId, first) = await shop.CardPageAsync();
        first.TypeCard("POSSIBLE", "Y", "Y");
        first.CaptureStatus = "DECLINED";
        Assert.Equal(PaymentErrors.CardDeclined, (await shop.WithAsync<IPaymentService, Result>(s => s.ConfirmAsync(userId, orderId))).Error);

        var links = new PaymentReturnLinks(new Uri("https://localhost/return"), new Uri("https://localhost/cancel"));
        var reference = (await shop.WithAsync<IPaymentService, Result<string>>(s => s.StartCardAsync(userId, orderId, links))).Value;
        var second = shop.PayPal.Order(reference);
        second.TypeCard("POSSIBLE", "Y", "Y");
        Assert.True((await shop.WithAsync<IPaymentService, Result>(s => s.ConfirmAsync(userId, orderId))).IsSuccess);

        Assert.Equal(second.CaptureId, (await shop.PaymentOfAsync(orderId)).CaptureReference);
        Assert.Equal((1, 1), (first.Captures, second.Captures));
        Assert.True((await shop.WithAsync<IOrderService, Result>(s => s.CancelAsync(userId, orderId))).IsSuccess);
        Assert.Equal([60m], second.Refunds);
    }

    [Fact]
    public async Task A_refund_that_waits_survives_the_deleted_account()
    {
        await using var shop = new PayPalShop(factory);
        using var client = shop.CreateClient();
        var (customer, userId, orderId, atPayPal) = await shop.ApprovedAsync();
        await shop.WithAsync<IPaymentService, Result>(s => s.ConfirmAsync(userId, orderId));
        atPayPal.RefundStatus = "PENDING";
        await shop.WithAsync<IOrderService, Result>(s => s.CancelAsync(userId, orderId));
        Assert.Equal(PaymentStatus.RefundPending, (await shop.PaymentOfAsync(orderId)).Status);

        var deleted = await customer.Client.SubmitFormAsync("/Profile/Delete", new Dictionary<string, string> { ["Password"] = customer.Password });
        Assert.Equal(HttpStatusCode.Redirect, deleted.StatusCode);
        Assert.Null(await factory.WithServiceAsync<UserManager<AppUser>, AppUser?>(users => users.FindByIdAsync(userId)));
        atPayPal.RefundStatus = "COMPLETED";

        await WaitForAsync(shop, client, orderId, PaymentStatus.Refunded);
    }
}
