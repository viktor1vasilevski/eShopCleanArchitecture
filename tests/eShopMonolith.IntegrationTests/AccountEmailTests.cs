using System.Diagnostics;
using System.Net;
using System.Text.RegularExpressions;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Messaging;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Infrastructure.Context;
using eShopMonolith.Infrastructure.Identity;
using eShopMonolith.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace eShopMonolith.IntegrationTests;

/// <summary>
/// Confirming the e-mail address and resetting a forgotten password, end to end: page → outbox → e-mail with a link →
/// page. The e-mails come from the real background sender (captured).
/// </summary>
[Collection(WebAppCollection.Name)]
public sealed partial class AccountEmailTests(EShopWebApplicationFactory factory)
{
    private const string ConfirmSubject = "Confirm your e-mail address";
    private const string ResetSubject = "Reset your password";

    [Fact]
    public async Task A_new_customer_confirms_the_address_through_the_emailed_link_and_can_then_order()
    {
        var customer = await factory.RegisterCustomerAsync(confirmEmail: false);
        var productId = await factory.CreateProductAsync(await factory.CreateCategoryAsync());
        await customer.AddToBasketAsync(productId);

        // Before: the checkout page explains it, and placing the order is refused.
        Assert.Contains("Please confirm your e-mail address.", await customer.Client.GetStringAsync("/Checkout"));
        var refused = await customer.CheckoutAsync();
        Assert.Equal(HttpStatusCode.OK, refused.StatusCode);
        Assert.Contains("Please confirm your e-mail address before your first order.", WebUtility.HtmlDecode(await refused.Content.ReadAsStringAsync()));

        var email = await factory.Emails.WaitForAsync(ConfirmSubject, customer.Email);
        var link = LinkIn(email.Body, "ConfirmEmail");
        // Opening the link changes nothing yet (mail scanners open links too); the button does.
        Assert.Equal(HttpStatusCode.OK, (await customer.Client.GetAsync(link)).StatusCode);
        Assert.False(await IsConfirmedAsync(customer.Email));
        var confirm = await customer.Client.SubmitFormAsync(link.PathAndQuery, "/Account/ConfirmEmail", LinkFields(link));

        Assert.Equal(HttpStatusCode.Redirect, confirm.StatusCode);
        Assert.True(await IsConfirmedAsync(customer.Email));
        Assert.Equal(HttpStatusCode.Redirect, (await customer.CheckoutAsync()).StatusCode);
    }

    [Fact]
    public async Task A_wrong_confirmation_token_is_refused()
    {
        var customer = await factory.RegisterCustomerAsync(confirmEmail: false);
        var userId = await UserIdOfAsync(customer.Email);

        var response = await customer.Client.SubmitFormAsync("/Account/ConfirmEmail", new Dictionary<string, string>
        {
            ["UserId"] = userId,
            ["Token"] = "not-a-token",
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("This link is not valid any more.", await response.Content.ReadAsStringAsync());
        Assert.False(await IsConfirmedAsync(customer.Email));
    }

    [Fact]
    public async Task A_forgotten_password_is_reset_through_the_emailed_link_once()
    {
        var customer = await factory.RegisterCustomerAsync();
        var newPassword = $"Bb2@{Guid.NewGuid():N}";
        using var anonymous = factory.CreateClientWithoutRedirects();

        var requested = await RequestResetAsync(anonymous, customer.Email);
        Assert.Equal(HttpStatusCode.Redirect, requested.StatusCode);

        var link = LinkIn((await factory.Emails.WaitForAsync(ResetSubject, customer.Email)).Body, "ResetPassword");
        var reset = await ResetAsync(anonymous, link, newPassword);

        Assert.Equal(HttpStatusCode.Redirect, reset.StatusCode);
        Assert.Equal("/Account/Login", reset.Headers.Location?.OriginalString);
        using var fresh = factory.CreateClientWithoutRedirects();
        Assert.Equal(HttpStatusCode.OK, (await fresh.LoginAsync(customer.Email, customer.Password)).StatusCode); // form again = failed
        Assert.Equal(HttpStatusCode.Redirect, (await fresh.LoginAsync(customer.Email, newPassword)).StatusCode);

        // The token is bound to the security stamp, which the reset changed: the same link does not work twice.
        var again = await ResetAsync(anonymous, link, $"Cc3#{Guid.NewGuid():N}");
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        Assert.Contains("This link is not valid any more.", await again.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task A_reset_also_confirms_the_address()
    {
        var customer = await factory.RegisterCustomerAsync(confirmEmail: false);
        using var anonymous = factory.CreateClientWithoutRedirects();
        await RequestResetAsync(anonymous, customer.Email);
        var link = LinkIn((await factory.Emails.WaitForAsync(ResetSubject, customer.Email)).Body, "ResetPassword");

        await ResetAsync(anonymous, link, $"Bb2@{Guid.NewGuid():N}");

        Assert.True(await IsConfirmedAsync(customer.Email));
    }

    [Fact]
    public async Task The_reset_link_of_one_customer_cannot_reset_another_one()
    {
        var ana = await factory.RegisterCustomerAsync();
        var bob = await factory.RegisterCustomerAsync();
        using var anonymous = factory.CreateClientWithoutRedirects();
        await RequestResetAsync(anonymous, ana.Email);
        var anasLink = LinkIn((await factory.Emails.WaitForAsync(ResetSubject, ana.Email)).Body, "ResetPassword");
        var fields = LinkFields(anasLink);
        fields["UserId"] = await UserIdOfAsync(bob.Email);
        fields["NewPassword"] = fields["ConfirmNewPassword"] = $"Bb2@{Guid.NewGuid():N}";

        var response = await anonymous.SubmitFormAsync(anasLink.PathAndQuery, "/Account/ResetPassword", fields);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("This link is not valid any more.", await response.Content.ReadAsStringAsync());
        using var fresh = factory.CreateClientWithoutRedirects();
        Assert.Equal(HttpStatusCode.Redirect, (await fresh.LoginAsync(bob.Email, bob.Password)).StatusCode);
    }

    [Fact]
    public async Task Unknown_addresses_the_admin_and_blocked_customers_get_the_same_answer_and_no_email()
    {
        var blocked = await factory.RegisterCustomerAsync();
        await BlockAsync(blocked.Email);
        var control = await factory.RegisterCustomerAsync();
        var unknown = $"nobody-{Guid.NewGuid():N}@test.local";
        using var anonymous = factory.CreateClientWithoutRedirects();

        var answers = new List<HttpResponseMessage>();
        foreach (var address in new[] { unknown, factory.AdminEmail, blocked.Email, control.Email })
            answers.Add(await RequestResetAsync(anonymous, address));

        // One answer for all: a redirect to the login page with the same message.
        Assert.All(answers, a => Assert.Equal(HttpStatusCode.Redirect, a.StatusCode));
        Assert.Single(answers.Select(a => a.Headers.Location?.OriginalString).Distinct());
        // The control was queued last; once its e-mail is out, the round that would have sent the others is done too.
        await factory.Emails.WaitForAsync(ResetSubject, control.Email);
        Assert.DoesNotContain(factory.Emails.Sent, e => e.Subject == ResetSubject && (e.To == unknown || e.To == factory.AdminEmail || e.To == blocked.Email));
        Assert.Equal(0, await CountResetMessagesAsync(blocked.Email));
    }

    [Fact]
    public async Task Blocking_a_customer_makes_a_waiting_reset_link_useless()
    {
        var customer = await factory.RegisterCustomerAsync();
        using var anonymous = factory.CreateClientWithoutRedirects();
        await RequestResetAsync(anonymous, customer.Email);
        var link = LinkIn((await factory.Emails.WaitForAsync(ResetSubject, customer.Email)).Body, "ResetPassword");

        await BlockAsync(customer.Email);
        var newPassword = $"Bb2@{Guid.NewGuid():N}";
        var reset = await ResetAsync(anonymous, link, newPassword);

        Assert.Contains("This link is not valid any more.", await reset.Content.ReadAsStringAsync());
        using var fresh = factory.CreateClientWithoutRedirects();
        Assert.Contains("temporarily locked", await (await fresh.LoginAsync(customer.Email, newPassword)).Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Asking_twice_within_the_minimum_interval_queues_one_email()
    {
        var customer = await factory.RegisterCustomerAsync();
        using var anonymous = factory.CreateClientWithoutRedirects();

        await RequestResetAsync(anonymous, customer.Email);
        await RequestResetAsync(anonymous, customer.Email);

        Assert.Equal(1, await CountResetMessagesAsync(customer.Email));
    }

    [Fact]
    public async Task Neither_the_outbox_nor_the_logs_nor_the_traces_hold_the_token()
    {
        var customer = await factory.RegisterCustomerAsync();
        using var anonymous = factory.CreateClientWithoutRedirects();
        await RequestResetAsync(anonymous, customer.Email);
        var link = LinkIn((await factory.Emails.WaitForAsync(ResetSubject, customer.Email)).Body, "ResetPassword");
        var token = LinkFields(link)["Token"];

        // The request a customer makes when opening the link: everything the app records about it.
        var tags = new List<string>();
        using (ListenToAllSpans(tags))
        {
            Assert.Equal(HttpStatusCode.OK, (await anonymous.GetAsync(link)).StatusCode);
            // The test server answers before the request's span ends: wait until the listener saw it, with its path.
            await WaitUntilAsync(() =>
            {
                lock (tags)
                    return tags.Any(t => t.Contains("/Account/ResetPassword", StringComparison.Ordinal));
            });
        }

        string[] recorded;
        lock (tags)
            recorded = [.. tags];
        // Measured: the ASP.NET Core instrumentation keeps the query's keys and redacts the values. If somebody switches
        // that off (OTEL_DOTNET_EXPERIMENTAL_ASPNETCORE_DISABLE_URL_QUERY_REDACTION), this test fails.
        Assert.Contains("url.query=?userId=Redacted&token=Redacted", recorded);
        Assert.DoesNotContain(recorded, t => t.Contains(token, StringComparison.Ordinal));
        Assert.DoesNotContain(factory.Logs.Entries, e => e.Message.Contains(token, StringComparison.Ordinal));
        var payloads = await factory.WithServiceAsync<AppDbContext, List<string>>(db =>
            db.Set<OutboxMessage>().Where(m => m.Type.StartsWith(AccountEmailMessage.TypePrefix)).Select(m => m.Payload).ToListAsync());
        Assert.DoesNotContain(payloads, p => p.Contains(token, StringComparison.Ordinal) || p.Contains(customer.Email, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_customer_can_ask_for_a_new_confirmation_link()
    {
        var customer = await factory.RegisterCustomerAsync(confirmEmail: false);
        await factory.Emails.WaitForAsync(ConfirmSubject, customer.Email);
        // The first one went out at registration; the next is allowed after the minimum interval only.
        await BackdateAccountEmailsAsync(customer.Email);

        var resend = await customer.Client.SubmitFormAsync("/Profile", "/Account/ResendConfirmation?returnUrl=%2FCheckout", new Dictionary<string, string>());

        Assert.Equal(HttpStatusCode.Redirect, resend.StatusCode);
        Assert.Equal("/Checkout", resend.Headers.Location?.OriginalString);
        await WaitUntilAsync(() => factory.Emails.Sent.Count(e => e.Subject == ConfirmSubject && e.To == customer.Email) == 2);
    }

    [Fact]
    public async Task Asking_for_reset_links_too_fast_is_limited()
    {
        // A second app instance on the same database, with a low "auth" limit (per IP) just for this test.
        await using var limited = factory.WithWebHostBuilder(b => b.UseSetting("RateLimiting:AuthPermitLimit", "2"));
        using var client = limited.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = EShopWebApplicationFactory.BaseAddress,
        });

        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 3; i++)
            statuses.Add((await RequestResetAsync(client, $"nobody-{Guid.NewGuid():N}@test.local")).StatusCode);

        Assert.Equal([HttpStatusCode.Redirect, HttpStatusCode.Redirect, HttpStatusCode.TooManyRequests], statuses);
    }

    [Fact]
    public void The_links_have_their_own_lifespans()
    {
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;

        Assert.Equal(TimeSpan.FromHours(1), services.GetRequiredService<IOptions<PasswordResetTokenProviderOptions>>().Value.TokenLifespan);
        Assert.Equal(TimeSpan.FromDays(3), services.GetRequiredService<IOptions<DataProtectionTokenProviderOptions>>().Value.TokenLifespan);
        Assert.Equal(AccountTokens.PasswordResetProviderName,
            services.GetRequiredService<IOptions<IdentityOptions>>().Value.Tokens.PasswordResetTokenProvider);
    }

    private static Task<HttpResponseMessage> RequestResetAsync(HttpClient client, string email) =>
        client.SubmitFormAsync("/Account/ForgotPassword", new Dictionary<string, string> { ["Email"] = email });

    private static Task<HttpResponseMessage> ResetAsync(HttpClient client, Uri link, string newPassword)
    {
        var fields = LinkFields(link);
        fields["NewPassword"] = newPassword;
        fields["ConfirmNewPassword"] = newPassword;
        return client.SubmitFormAsync(link.PathAndQuery, "/Account/ResetPassword", fields);
    }

    /// <summary>The link to <paramref name="action"/> in an e-mail body.</summary>
    private static Uri LinkIn(string body, string action)
    {
        var match = LinkRegex().Match(body);
        Assert.True(match.Success, "The e-mail contains no link.");
        var link = new Uri(match.Value);
        Assert.Equal($"/Account/{action}", link.AbsolutePath);
        Assert.Equal(EShopWebApplicationFactory.BaseAddress.Authority, link.Authority); // Shop:PublicBaseUrl
        return link;
    }

    /// <summary>The hidden form fields the page fills from the link.</summary>
    private static Dictionary<string, string> LinkFields(Uri link)
    {
        var query = QueryHelpers.ParseQuery(link.Query);
        return new Dictionary<string, string> { ["UserId"] = query["userId"].ToString(), ["Token"] = query["token"].ToString() };
    }

    private Task<string> UserIdOfAsync(string email) =>
        factory.WithServiceAsync<UserManager<AppUser>, string>(async users => (await users.FindByEmailAsync(email))!.Id);

    private Task<bool> IsConfirmedAsync(string email) =>
        factory.WithServiceAsync<UserManager<AppUser>, bool>(async users => (await users.FindByEmailAsync(email))!.EmailConfirmed);

    private async Task BlockAsync(string email)
    {
        var userId = await UserIdOfAsync(email);
        var blocked = await factory.WithServiceAsync<ICustomerDirectory, bool>(async d => (await d.SetBlockedAsync(userId, blocked: true)).IsSuccess);
        Assert.True(blocked);
    }

    private async Task<int> CountResetMessagesAsync(string email)
    {
        var userId = await UserIdOfAsync(email);
        var type = AccountEmailMessage.TypeFor(AccountEmailKind.ResetPassword);
        return await factory.WithServiceAsync<AppDbContext, int>(db =>
            db.Set<OutboxMessage>().CountAsync(m => m.Type == type && db.Set<Customer>().Any(c => c.Id == m.CustomerId && c.UserId == userId)));
    }

    /// <summary>Moves the customer's account e-mails back in time, as if the minimum interval had passed.</summary>
    private async Task BackdateAccountEmailsAsync(string email)
    {
        var userId = await UserIdOfAsync(email);
        var past = DateTime.UtcNow - AccountEmailMessage.MinInterval - TimeSpan.FromMinutes(1);
        await factory.WithServiceAsync<AppDbContext, int>(db =>
            db.Set<OutboxMessage>()
                .Where(m => m.Type.StartsWith(AccountEmailMessage.TypePrefix) && db.Set<Customer>().Any(c => c.Id == m.CustomerId && c.UserId == userId))
                .ExecuteUpdateAsync(s => s.SetProperty(m => m.SentAtUtc, past)));
    }

    /// <summary>Every span name and tag value the app creates while the listener is alive (ASP.NET Core, OpenTelemetry, SQL).</summary>
    private static ActivityListener ListenToAllSpans(List<string> tags)
    {
        var listener = new ActivityListener
        {
            ShouldListenTo = _ => true,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activity =>
            {
                lock (tags)
                {
                    tags.Add(activity.DisplayName);
                    tags.AddRange(activity.TagObjects.Select(t => $"{t.Key}={t.Value}"));
                }
            },
        };
        ActivitySource.AddActivityListener(listener);
        return listener;
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(15);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
                throw new TimeoutException("The condition did not become true in time.");
            await Task.Delay(100);
        }
    }

    [GeneratedRegex(@"https?://\S+")]
    private static partial Regex LinkRegex();
}
