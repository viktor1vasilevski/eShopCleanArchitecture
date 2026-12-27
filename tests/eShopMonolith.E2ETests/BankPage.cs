using System.Net;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace eShopMonolith.E2ETests;

/// <summary>
/// The page of the fake bank, on <b>another site</b> (<see cref="Host"/>, not another port of localhost): only so does
/// the browser apply the two rules that can break a payment – the CSP's <c>form-action</c> on the way there, and
/// <c>SameSite</c> cookies on the way back.
/// </summary>
internal sealed class BankPage : IAsyncDisposable
{
    public const string Host = "bank.test";

    private readonly WebApplication _app;

    private BankPage(WebApplication app) => _app = app;

    public static async Task<BankPage> StartAsync(FakePaymentGateway bank, X509Certificate2 certificate)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseKestrelHttpsConfiguration();
        builder.WebHost.ConfigureKestrel(kestrel => kestrel.Listen(IPAddress.Loopback, 0, listen => listen.UseHttps(certificate)));
        var app = builder.Build();
        app.MapGet("/favicon.ico", () => Results.NoContent());
        app.MapGet("/pay/{reference}", (string reference) => bank.FindPurchase(reference) is { } purchase
            ? Results.Content(
                $"""
                <!DOCTYPE html><html lang="en"><head><title>Bank</title></head><body>
                <h1>Pay {purchase.Amount:0.00}</h1>
                <form method="post" action="/pay/{reference}"><button type="submit">Approve</button></form>
                <a href="{purchase.Links.Cancelled}">Back to the shop</a>
                </body></html>
                """, "text/html")
            : Results.NotFound());
        app.MapPost("/pay/{reference}", (string reference) =>
        {
            var purchase = bank.FindPurchase(reference)!;
            purchase.Approve();
            return Results.Redirect($"{purchase.Links.Approved}?token={reference}");
        });
        CardFieldsSdk.Map(app, bank);
        await app.StartAsync();

        var address = new Uri(app.Services.GetRequiredService<IServer>().Features.GetRequiredFeature<IServerAddressesFeature>().Addresses.Single());
        bank.PageOrigin = new Uri($"https://{Host}:{address.Port}");
        return new BankPage(app);
    }

    public ValueTask DisposeAsync() => _app.DisposeAsync();
}
