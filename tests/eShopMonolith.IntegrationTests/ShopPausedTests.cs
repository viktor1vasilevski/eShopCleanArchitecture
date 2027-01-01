using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using eShopMonolith.Infrastructure.Context;
using eShopMonolith.IntegrationTests.Infrastructure;
using eShopMonolith.Web.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace eShopMonolith.IntegrationTests;

/// <summary>What visitors read while the free database is paused until the next month, and that no error page needs it.</summary>
[Collection(WebAppCollection.Name)]
public sealed class ShopPausedTests(EShopWebApplicationFactory factory)
{
    [Theory]
    [InlineData("2027-07-18T09:30:00Z", "We'll be back on 1 August", "on 1 August, in 14 days")]
    [InlineData("2026-12-27T21:04:00Z", "We'll be back on 1 January", "on 1 January, in 5 days")]
    [InlineData("2028-02-28T12:00:00Z", "We'll be back on 1 March", "on 1 March, in 2 days")]
    [InlineData("2027-07-31T23:59:00Z", "We'll be back tomorrow", "tomorrow")]
    // Not a new pause: the free amount cannot be used up within one day.
    [InlineData("2027-08-01T00:00:00Z", "We're opening again", "in a few minutes")]
    [InlineData("2027-08-01T23:59:00Z", "We're opening again", "in a few minutes")]
    // Still 31 July in UTC, which is what the free amount goes by.
    [InlineData("2027-08-01T01:30:00+02:00", "We'll be back tomorrow", "tomorrow")]
    public void The_shop_opens_on_the_first_of_the_next_month(string now, string title, string opens)
    {
        var page = ShopPausedViewModel.At(DateTimeOffset.Parse(now, CultureInfo.InvariantCulture));

        Assert.Equal(title, page.Title);
        Assert.Equal(opens, page.Opens);
        Assert.EndsWith($"It opens again by itself {opens}.", page.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("2027-07-31T23:00:00Z", 60)]
    [InlineData("2027-07-30T00:00:00Z", 2 * 24 * 60)]
    [InlineData("2027-08-01T10:00:00Z", 5)]
    public void Programs_are_told_to_come_back_when_it_opens(string now, int minutes) =>
        Assert.Equal(TimeSpan.FromMinutes(minutes), ShopPausedViewModel.At(DateTimeOffset.Parse(now, CultureInfo.InvariantCulture)).RetryAfter);

    [Fact]
    public void Only_the_error_of_the_free_amount_counts_also_inside_another()
    {
        var usedUp = DatabaseRefusal.Error(DatabaseRefusal.FreeAmountUsedUp);

        Assert.True(FreeDatabase.IsUsedUp(usedUp));
        Assert.True(FreeDatabase.IsUsedUp(new InvalidOperationException("", new DbUpdateException("", usedUp))));
        Assert.True(FreeDatabase.IsUsedUp(new AggregateException(new TimeoutException(), usedUp)));
        Assert.False(FreeDatabase.IsUsedUp(DatabaseRefusal.Error(DatabaseRefusal.LoginFailed)));
        Assert.False(FreeDatabase.IsUsedUp(new InvalidOperationException("42119")));
        Assert.False(FreeDatabase.IsUsedUp(null));
    }

    [Fact]
    public async Task A_visitor_reads_why_and_until_when()
    {
        using var client = factory.CreateClientWithoutRedirects();

        var response = await SendAsync(client, HttpMethod.Get, "/");

        var html = await AssertPausedPageAsync(response);
        Assert.Contains("It is a learning project that runs on free cloud resources", html);
        Assert.Contains("Your account, your basket and your orders are safe.", html);
        // Trying again, or the way back to the shop, would end on the same page.
        Assert.DoesNotContain("Back to the shop", html);
        Assert.DoesNotContain("Trace ID", html);
        Assert.DoesNotContain("Log in", html);
        Assert.DoesNotContain("secret internals", html);
        Assert.InRange(response.Headers.RetryAfter!.Delta!.Value, TimeSpan.FromMinutes(1), TimeSpan.FromDays(31));
        Assert.True(response.Headers.CacheControl!.NoStore);
        Assert.Contains("default-src 'self'", response.Headers.GetValues("Content-Security-Policy").Single());
    }

    [Fact]
    public async Task A_signed_in_customer_reads_it_too_although_the_menu_counts_the_basket_in_the_database()
    {
        var customer = await factory.RegisterCustomerAsync();

        await AssertPausedPageAsync(await SendAsync(customer.Client, HttpMethod.Get, "/Orders"));
        // A missing page has the shop's menu, so it needs the database as well.
        await AssertPausedPageAsync(await SendAsync(customer.Client, HttpMethod.Get, $"/no-such-page-{Guid.NewGuid():N}"));
    }

    [Fact]
    public async Task An_admin_reads_it_too()
    {
        using var client = await factory.CreateAdminClientAsync();

        await AssertPausedPageAsync(await SendAsync(client, HttpMethod.Get, "/Admin"));
    }

    [Theory]
    [InlineData(DatabaseRefusal.FreeAmountUsedUp, HttpStatusCode.ServiceUnavailable, "The shop is taking a break.")]
    [InlineData(DatabaseRefusal.LoginFailed, HttpStatusCode.InternalServerError, "Something went wrong")]
    public async Task The_error_page_works_when_the_sign_in_is_due_for_its_check(int sqlError, HttpStatusCode status, string text)
    {
        // Every request is due: the check itself fails, before any page is reached.
        await using var app = factory.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
            services.PostConfigure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.Zero)));
        var customer = await factory.RegisterCustomerAsync();
        using var client = app.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = EShopWebApplicationFactory.BaseAddress,
        });
        Assert.Equal(HttpStatusCode.Redirect, (await client.LoginAsync(customer.Email, customer.Password)).StatusCode);

        var response = await SendAsync(client, HttpMethod.Get, "/Home/Privacy", sqlError);

        Assert.Equal(status, response.StatusCode);
        Assert.Contains(text, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Another_error_of_the_database_is_still_something_went_wrong()
    {
        var customer = await factory.RegisterCustomerAsync();

        var response = await SendAsync(customer.Client, HttpMethod.Get, "/Orders", DatabaseRefusal.LoginFailed);

        var html = await response.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Contains("Something went wrong", html);
        Assert.Contains("Trace ID", html);
        Assert.Contains("""href="/" """.TrimEnd(), html);
        Assert.DoesNotContain("secret internals", html);
        Assert.Null(response.Headers.RetryAfter);
    }

    [Fact]
    public async Task A_script_gets_the_reason_as_json()
    {
        using var client = factory.CreateClientWithoutRedirects();

        var response = await SendAsync(client, HttpMethod.Get, "/", accept: "application/json");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.NotNull(response.Headers.RetryAfter);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.StartsWith("The shop is taking a break", body.GetProperty("message").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task It_is_logged_as_a_warning_because_the_shop_is_not_broken()
    {
        using var client = factory.CreateClientWithoutRedirects();
        var path = $"/Products/Details/{Guid.NewGuid()}";

        await SendAsync(client, HttpMethod.Get, path);

        var entry = Assert.Single(factory.Logs.Entries, e =>
            e.Category.StartsWith("eShopMonolith.Web", StringComparison.Ordinal) && e.Message.Contains(path, StringComparison.Ordinal));
        Assert.Equal(LogLevel.Warning, entry.Level);
    }

    private static async Task<string> AssertPausedPageAsync(HttpResponseMessage response)
    {
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Contains("The shop is taking a break.", html);
        Assert.Contains(ShopPausedViewModel.At(DateTimeOffset.UtcNow).Title, html);
        return html;
    }

    private static async Task<HttpResponseMessage> SendAsync(
        HttpClient client, HttpMethod method, string path, int sqlError = DatabaseRefusal.FreeAmountUsedUp, string accept = "text/html")
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Add(DatabaseRefusal.Header, sqlError.ToString(CultureInfo.InvariantCulture));
        request.Headers.Accept.ParseAdd(accept);
        return await client.SendAsync(request);
    }
}
