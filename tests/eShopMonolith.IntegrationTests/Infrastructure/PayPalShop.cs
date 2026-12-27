using System.Net.Http.Headers;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Order;
using eShopMonolith.Application.Requests.Payment;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Domain.Enums;
using eShopMonolith.Infrastructure.Background;
using eShopMonolith.Infrastructure.Context;
using eShopMonolith.Infrastructure.Identity;
using eShopMonolith.Infrastructure.Options;
using eShopMonolith.Infrastructure.Payments;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace eShopMonolith.IntegrationTests.Infrastructure;

/// <summary>The whole shop with its real PayPal connection and background work; only PayPal's server is a fake.</summary>
internal sealed class PayPalShop : IAsyncDisposable
{
    public const string WebhookPath = "/webhooks/paypal";

    private readonly EShopWebApplicationFactory _factory;
    private readonly WebApplicationFactory<Program> _host;

    public PayPalShop(EShopWebApplicationFactory factory, Action<IWebHostBuilder>? configure = null)
    {
        _factory = factory;
        _host = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("PayPalUs:ClientId", PayPal.ClientId);
            builder.UseSetting("PayPalUs:ClientSecret", PayPal.ClientSecret);
            builder.UseSetting("PayPalUs:WebhookId", PayPal.WebhookId);
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<IPaymentGateway>(s => s.GetRequiredService<PayPalGateway>()); // instead of the bank
                services.AddHttpClient(PayPalOptions.HttpClientName).ConfigurePrimaryHttpMessageHandler(PayPal.CreateHandler);
                services.AddSingleton<ISweepTask, PaymentSweepTask>();
            });
            configure?.Invoke(builder);
        });
    }

    public FakePayPal PayPal { get; } = new();

    public HttpClient CreateClient() => _host.CreateClient(
        new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = EShopWebApplicationFactory.BaseAddress });

    public async Task<T> WithAsync<TService, T>(Func<TService, Task<T>> action)
        where TService : notnull
    {
        await using var scope = _host.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<TService>());
    }

    /// <summary>A checkout of 2 units at 30.00; the customer approved at PayPal and has not come back yet.</summary>
    public async Task<PayPalPurchase> ApprovedAsync()
    {
        var purchase = await StartedAsync(PaymentChannel.ProviderPage);
        purchase.AtPayPal.Status = "APPROVED";
        return purchase;
    }

    /// <summary>The same checkout, but the customer sees the card fields and has typed nothing yet.</summary>
    public Task<PayPalPurchase> CardPageAsync() => StartedAsync(PaymentChannel.Card);

    private async Task<PayPalPurchase> StartedAsync(PaymentChannel channel)
    {
        var customer = await _factory.RegisterCustomerAsync();
        var userId = await _factory.WithServiceAsync<UserManager<AppUser>, string>(async users => (await users.FindByEmailAsync(customer.Email))!.Id);
        await customer.AddToBasketAsync(await _factory.CreateProductAsync(await _factory.CreateCategoryAsync(), price: 30m, stock: 5), quantity: 2);

        var orderId = (await WithAsync<ICheckoutService, Result<Guid>>(s => s.PlaceOrderAsync(
            userId, new CheckoutRequest("Ana", "Main 1", "Skopje", "1000", "North Macedonia", "+389 70 000 000", PaymentMethod.Online, channel)))).Value;
        var links = new PaymentReturnLinks(new Uri("https://localhost/return"), new Uri("https://localhost/cancel"));
        Assert.True((await WithAsync<IPaymentService, Result<string>>(s => channel == PaymentChannel.Card
            ? s.StartCardAsync(userId, orderId, links)
            : s.StartAsync(userId, orderId, links))).IsSuccess);

        return new PayPalPurchase(customer, userId, orderId, PayPal.Order((await PaymentOfAsync(orderId)).ProviderReference!));
    }

    public Task<Payment> PaymentOfAsync(Guid orderId) => _factory.WithServiceAsync<AppDbContext, Payment>(db =>
        db.Set<Order>().AsNoTracking().Where(o => o.Id == orderId).Select(o => o.Payment!).SingleAsync());

    /// <summary>Over HTTP, as PayPal does it.</summary>
    public async Task<HttpResponseMessage> PostAsync(PaymentNotification message)
    {
        using var client = CreateClient();
        using var request = ToRequest(message);
        return await client.SendAsync(request);
    }

    public static HttpRequestMessage ToRequest(PaymentNotification message)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, WebhookPath) { Content = new ReadOnlyMemoryContent(message.Body) };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        foreach (var (name, value) in message.Headers)
            Assert.True(request.Headers.TryAddWithoutValidation(name, value));
        return request;
    }

    public ValueTask DisposeAsync() => _host.DisposeAsync();
}

internal sealed record PayPalPurchase(TestCustomer Customer, string UserId, Guid OrderId, FakePayPalOrder AtPayPal);
