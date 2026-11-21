using System.Net;
using eShopMonolith.Infrastructure.Extensions;
using eShopMonolith.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace eShopMonolith.IntegrationTests;

/// <summary>Phase 12 D: forwarded headers, Secure cookies, the status page, the security stamp interval.</summary>
[Collection(WebAppCollection.Name)]
public sealed class WebHardeningTests(EShopWebApplicationFactory factory)
{
    [Fact]
    public async Task Every_cookie_is_secure_outside_development()
    {
        var client = factory.CreateClientWithoutRedirects();

        var page = await client.GetAsync("/Account/Login");
        var password = await client.LoginAsync(factory.AdminEmail, factory.AdminPassword); // the two-factor cookie
        var login = await client.SubmitFormAsync(password.Headers.Location!.OriginalString, "/Account/LoginWithCode",
            new Dictionary<string, string> { ["Code"] = Totp.Code(factory.AdminAuthenticatorKey) }); // the sign-in cookie

        var cookies = page.Headers.GetValues("Set-Cookie")
            .Concat(password.Headers.GetValues("Set-Cookie"))
            .Concat(login.Headers.GetValues("Set-Cookie"))
            .ToList();
        Assert.Contains(cookies, c => c.StartsWith("Identity.TwoFactorUserId=", StringComparison.Ordinal));
        Assert.Contains(cookies, c => c.StartsWith(".AspNetCore.Antiforgery.", StringComparison.Ordinal));
        Assert.Contains(cookies, c => c.StartsWith(".AspNetCore.Identity.Application=", StringComparison.Ordinal));
        Assert.All(cookies, c => Assert.Contains("; secure", c, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task A_post_without_an_anti_forgery_token_is_refused()
    {
        // Cross-site request forgery: another site can make the browser post our forms, but it cannot read the token.
        var client = factory.CreateClientWithoutRedirects();

        var response = await client.PostAsync("/Account/Login", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["Email"] = factory.AdminEmail,
            ["Password"] = factory.AdminPassword,
        }));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.DoesNotContain(response.Headers.TryGetValues("Set-Cookie", out var cookies) ? cookies : [],
            c => c.StartsWith(".AspNetCore.Identity.Application=", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("https://evil.example/phish")]
    [InlineData("//evil.example/phish")]
    [InlineData("/\\evil.example/phish")]
    public async Task Login_never_redirects_to_another_site(string returnUrl)
    {
        // Open redirect: a link to our login page must not send the user on to a look-alike site after signing in.
        var client = factory.CreateClientWithoutRedirects();

        // Both steps carry the return URL: the password step to the code page, the code step to the target.
        var response = await client.LoginWithCodeAsync(factory.AdminEmail, factory.AdminPassword, factory.AdminAuthenticatorKey, returnUrl);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/Admin", response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task The_status_page_cannot_be_called_directly()
    {
        var client = factory.CreateClientWithoutRedirects();

        // Directly: nobody may choose the code (no fake 500s in the logs).
        var direct = await client.GetAsync("/Home/HttpStatus?code=500");
        // Through the middleware, for a real error: the friendly page keeps the real code.
        var missing = await client.GetAsync($"/no-such-page-{Guid.NewGuid():N}");

        Assert.Equal(HttpStatusCode.NotFound, direct.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Contains("text/html", missing.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public void Sign_in_cookies_are_checked_against_the_security_stamp_every_five_minutes()
    {
        var options = factory.Services.GetRequiredService<IOptions<SecurityStampValidatorOptions>>().Value;

        Assert.Equal(TimeSpan.FromMinutes(5), options.ValidationInterval);
        Assert.Equal(InfrastructureServiceCollectionExtensions.SecurityStampInterval, options.ValidationInterval);
    }

    [Fact]
    public async Task With_forwarded_headers_each_client_has_its_own_limit_and_cannot_fake_its_address()
    {
        // The Azure setting (ASPNETCORE_FORWARDEDHEADERS_ENABLED, Bicep) on a second app instance with a low login limit.
        await using var azureLike = factory.WithWebHostBuilder(b => b
            .UseSetting("FORWARDEDHEADERS_ENABLED", "true")
            .UseSetting("RateLimiting:AuthPermitLimit", "2"));
        var client = azureLike.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = EShopWebApplicationFactory.BaseAddress,
        });

        // App Service's front end appends the real client address as the LAST value of X-Forwarded-For.
        // A real login form (with its anti-forgery token – without one the request is refused before the limiter) for an
        // unknown e-mail: 200 with "invalid login" once past the limiter, 429 when the limiter stops it.
        async Task<HttpStatusCode> PostLoginFromAsync(string forwardedFor)
        {
            client.DefaultRequestHeaders.Remove("X-Forwarded-For");
            client.DefaultRequestHeaders.Add("X-Forwarded-For", forwardedFor);
            return (await client.LoginAsync($"nobody-{Guid.NewGuid():N}@test.local", "Wrong1!pass")).StatusCode;
        }

        var first = $"203.0.113.{Random.Shared.Next(1, 254)}";
        var second = $"198.51.100.{Random.Shared.Next(1, 254)}";

        Assert.Equal(HttpStatusCode.OK, await PostLoginFromAsync(first));
        Assert.Equal(HttpStatusCode.OK, await PostLoginFromAsync(first));
        Assert.Equal(HttpStatusCode.TooManyRequests, await PostLoginFromAsync(first));
        // Another client: its own bucket.
        Assert.Equal(HttpStatusCode.OK, await PostLoginFromAsync(second));
        // The first client puts a fake address in front: only the last one (added by the platform) counts.
        Assert.Equal(HttpStatusCode.TooManyRequests, await PostLoginFromAsync($"192.0.2.77, {first}"));
    }
}
