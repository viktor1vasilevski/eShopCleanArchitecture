using System.Net;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Order;
using eShopMonolith.Application.Requests.Payment;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Enums;
using eShopMonolith.Infrastructure.Auditing;
using eShopMonolith.Infrastructure.Background;
using eShopMonolith.Infrastructure.Context;
using eShopMonolith.Infrastructure.Identity;
using eShopMonolith.Infrastructure.Options;
using eShopMonolith.Infrastructure.Payments;
using eShopMonolith.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace eShopMonolith.IntegrationTests;

/// <summary>The whole shop with its real PayPal connection and background work; only PayPal's server is a fake.</summary>
[Collection(WebAppCollection.Name)]
public sealed class PayPalShopTests(EShopWebApplicationFactory factory)
{
    private readonly FakePayPal _payPal = new();

    private WebApplicationFactory<Program> CreateShop() => factory.WithWebHostBuilder(builder =>
    {
        builder.UseSetting("PayPalUs:ClientId", _payPal.ClientId);
        builder.UseSetting("PayPalUs:ClientSecret", _payPal.ClientSecret);
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IPaymentGateway>(s => s.GetRequiredService<PayPalGateway>()); // instead of the bank
            services.AddHttpClient(PayPalOptions.HttpClientName).ConfigurePrimaryHttpMessageHandler(_payPal.CreateHandler);
            services.AddSingleton<ISweepTask, PaymentSweepTask>();
        });
    });

    private static async Task<T> WithAsync<TService, T>(WebApplicationFactory<Program> shop, Func<TService, Task<T>> action)
        where TService : notnull
    {
        await using var scope = shop.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<TService>());
    }

    /// <summary>A checkout of 2 units at 30.00; the customer approved at PayPal and has not come back yet.</summary>
    private async Task<(TestCustomer Customer, string UserId, Guid OrderId, FakePayPalOrder AtPayPal)> ApprovedAsync(WebApplicationFactory<Program> shop)
    {
        var customer = await factory.RegisterCustomerAsync();
        var userId = await factory.WithServiceAsync<UserManager<AppUser>, string>(async users => (await users.FindByEmailAsync(customer.Email))!.Id);
        await customer.AddToBasketAsync(await factory.CreateProductAsync(await factory.CreateCategoryAsync(), price: 30m, stock: 5), quantity: 2);

        var orderId = (await WithAsync<ICheckoutService, Result<Guid>>(shop, s => s.PlaceOrderAsync(
            userId, new CheckoutRequest("Ana", "Main 1", "Skopje", "1000", "North Macedonia", "+389 70 000 000", PaymentMethod.Online)))).Value;
        var links = new PaymentReturnLinks(new Uri("https://localhost/return"), new Uri("https://localhost/cancel"));
        Assert.True((await WithAsync<IPaymentService, Result<string>>(shop, s => s.StartAsync(userId, orderId, links))).IsSuccess);

        var atPayPal = _payPal.Order((await PaymentOfAsync(orderId)).ProviderReference!);
        atPayPal.Status = "APPROVED";
        return (customer, userId, orderId, atPayPal);
    }

    private Task<Payment> PaymentOfAsync(Guid orderId) => factory.WithServiceAsync<AppDbContext, Payment>(db =>
        db.Set<Order>().AsNoTracking().Where(o => o.Id == orderId).Select(o => o.Payment!).SingleAsync());

    private async Task WaitForAsync(HttpClient client, Guid orderId, PaymentStatus status)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(15);
        while ((await PaymentOfAsync(orderId)).Status != status)
        {
            Assert.True(DateTime.UtcNow < deadline, $"The payment did not become {status}: {(await PaymentOfAsync(orderId)).Status}.");
            // Somebody uses the shop: only then does the background work run.
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/ready")).StatusCode);
            await Task.Delay(200);
        }
    }

    [Fact]
    public async Task Everybody_sees_that_PayPal_is_accepted_and_checkout_has_its_button()
    {
        await using var shop = CreateShop();
        using var client = shop.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = EShopWebApplicationFactory.BaseAddress });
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
    public async Task A_customer_pays_cancels_and_gets_the_money_back()
    {
        await using var shop = CreateShop();
        var (_, userId, orderId, atPayPal) = await ApprovedAsync(shop);

        Assert.True((await WithAsync<IPaymentService, Result>(shop, s => s.ConfirmAsync(userId, orderId))).IsSuccess);
        var payment = await PaymentOfAsync(orderId);
        Assert.Equal(("PayPal", PaymentStatus.Completed, atPayPal.CaptureId), (payment.Provider, payment.Status, payment.CaptureReference));

        Assert.True((await WithAsync<IOrderService, Result>(shop, s => s.CancelAsync(userId, orderId))).IsSuccess);
        Assert.Equal(PaymentStatus.Refunded, (await PaymentOfAsync(orderId)).Status);
        Assert.Equal([60m], atPayPal.Refunds);

        // The activity page shows how the payment went, and never the address where it can be paid.
        var changes = (await factory.WithServiceAsync<AppDbContext, List<AuditEntry>>(db =>
                db.Set<AuditEntry>().AsNoTracking().Where(e => e.EntityId == payment.Id).ToListAsync()))
            .SelectMany(e => e.ReadChanges()).ToList();
        Assert.Contains(changes, c => (c.Property, c.From, c.To) == ("Status", "Started", "Completed"));
        Assert.Contains(changes, c => (c.Property, c.From, c.To) == ("Status", "RefundPending", "Refunded"));
        Assert.All(changes.Where(c => c.Property == nameof(Payment.ApprovalUrl)), c => Assert.Null(c.To));

        string[] secrets = [_payPal.ClientId, _payPal.ClientSecret, atPayPal.ApprovalUrl, FakePayPal.PayerEmail, .. _payPal.IssuedTokens];
        Assert.All(factory.Logs.Entries, e => Assert.All(secrets, s =>
            Assert.DoesNotContain(s, $"{e.Message} {e.Exception}", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task A_customer_who_approved_and_closed_the_browser_still_gets_the_order()
    {
        await using var shop = CreateShop();
        using var client = shop.CreateClient();
        var (_, _, orderId, atPayPal) = await ApprovedAsync(shop);
        await factory.WithServiceAsync<AppDbContext, int>(db => db.Set<Order>().Where(o => o.Id == orderId).Select(o => o.Payment!)
            .ExecuteUpdateAsync(u => u.SetProperty(p => p.CreatedAtUtc, DateTime.UtcNow.AddHours(-2))));

        await WaitForAsync(client, orderId, PaymentStatus.Completed);

        Assert.Equal("COMPLETED", atPayPal.Status);
    }

    [Fact]
    public async Task A_refund_that_waits_survives_the_deleted_account()
    {
        await using var shop = CreateShop();
        using var client = shop.CreateClient();
        var (customer, userId, orderId, atPayPal) = await ApprovedAsync(shop);
        await WithAsync<IPaymentService, Result>(shop, s => s.ConfirmAsync(userId, orderId));
        atPayPal.RefundStatus = "PENDING";
        await WithAsync<IOrderService, Result>(shop, s => s.CancelAsync(userId, orderId));
        Assert.Equal(PaymentStatus.RefundPending, (await PaymentOfAsync(orderId)).Status);

        var deleted = await customer.Client.SubmitFormAsync("/Profile/Delete", new Dictionary<string, string> { ["Password"] = customer.Password });
        Assert.Equal(HttpStatusCode.Redirect, deleted.StatusCode);
        Assert.Null(await factory.WithServiceAsync<UserManager<AppUser>, AppUser?>(users => users.FindByIdAsync(userId)));
        atPayPal.RefundStatus = "COMPLETED";

        await WaitForAsync(client, orderId, PaymentStatus.Refunded);
    }
}
