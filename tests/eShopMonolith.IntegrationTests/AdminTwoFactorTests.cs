using System.Net;
using System.Text.RegularExpressions;
using eShopMonolith.Application.Auditing;
using eShopMonolith.Infrastructure.Auditing;
using eShopMonolith.Infrastructure.Context;
using eShopMonolith.Infrastructure.Identity;
using eShopMonolith.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace eShopMonolith.IntegrationTests;

/// <summary>
/// Two-factor sign-in for the admin: required for the admin area, set up with a QR code / key and a first
/// code, a code at every sign-in, recovery codes that work once, wrong codes that count towards lockout.
/// </summary>
[Collection(WebAppCollection.Name)]
public sealed partial class AdminTwoFactorTests(EShopWebApplicationFactory factory)
{
    [Fact]
    public async Task An_admin_without_two_factor_must_set_it_up_before_the_admin_area_opens()
    {
        var (email, password, _) = await factory.CreateAdminAsync(withTwoFactor: false);
        using var client = factory.CreateClientWithoutRedirects();
        await client.LoginAsync(email, password);

        // A password alone opens nothing in the admin area – every page sends the admin to the set-up.
        var dashboard = await client.GetAsync("/Admin/Products");
        Assert.Equal(HttpStatusCode.Redirect, dashboard.StatusCode);
        Assert.Equal("/Admin/TwoFactor", dashboard.Headers.Location?.OriginalString);

        var setup = await client.GetStringAsync("/Admin/TwoFactor");
        Assert.Contains("data:image/png;base64,", setup, StringComparison.Ordinal); // the QR code, without a script
        var key = KeyOn(setup);
        Assert.Equal(await AuthenticatorKeyOfAsync(email), key);

        var enabled = await client.SubmitFormAsync("/Admin/TwoFactor", "/Admin/TwoFactor/Enable",
            new Dictionary<string, string> { ["Code"] = Totp.Code(key) });

        Assert.Equal(HttpStatusCode.OK, enabled.StatusCode);
        Assert.Equal(10, RecoveryCodesOn(await enabled.Content.ReadAsStringAsync()).Count);
        // This session proved the second factor: the admin area opens now.
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/Admin/Products")).StatusCode);
        Assert.Contains(await EventsAsync(email), e => e.Action == AuditAction.TwoFactorEnabled && e.ActorKind == AuditActorKind.Admin);
    }

    [Fact]
    public async Task A_wrong_first_code_does_not_turn_two_factor_on()
    {
        var (email, password, _) = await factory.CreateAdminAsync(withTwoFactor: false);
        using var client = factory.CreateClientWithoutRedirects();
        await client.LoginAsync(email, password);
        var key = KeyOn(await client.GetStringAsync("/Admin/TwoFactor"));

        var refused = await client.SubmitFormAsync("/Admin/TwoFactor", "/Admin/TwoFactor/Enable",
            new Dictionary<string, string> { ["Code"] = Totp.StaleCode(key) });

        Assert.Equal(HttpStatusCode.OK, refused.StatusCode);
        Assert.Contains("The code is not valid.", await refused.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.False(await TwoFactorEnabledAsync(email));
        // The same key is shown again: the QR code already scanned stays valid.
        Assert.Equal(key, KeyOn(await refused.Content.ReadAsStringAsync()));
    }

    [Fact]
    public async Task Every_sign_in_needs_the_code_after_the_password()
    {
        var (email, password, key) = await factory.CreateAdminAsync();
        using var client = factory.CreateClientWithoutRedirects();

        var passwordStep = await client.LoginAsync(email, password);
        Assert.StartsWith("/Account/LoginWithCode", passwordStep.Headers.Location?.OriginalString);
        // Between the steps the admin is not signed in.
        Assert.StartsWith("/Account/Login", (await client.GetAsync("/Admin/Products")).Headers.Location!.PathAndQuery);

        var codeStep = await client.SubmitFormAsync(passwordStep.Headers.Location!.OriginalString, "/Account/LoginWithCode",
            new Dictionary<string, string> { ["Code"] = Totp.Code(key!) });

        Assert.Equal("/Admin", codeStep.Headers.Location?.OriginalString);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/Admin/Products")).StatusCode);
    }

    [Fact]
    public async Task Wrong_codes_count_towards_the_lockout_like_wrong_passwords()
    {
        var (email, password, key) = await factory.CreateAdminAsync();
        using var client = factory.CreateClientWithoutRedirects();
        var passwordStep = await client.LoginAsync(email, password);
        var codePage = passwordStep.Headers.Location!.OriginalString;

        HttpResponseMessage last = null!;
        for (var i = 0; i < 5; i++)
            last = await client.SubmitFormAsync(codePage, "/Account/LoginWithCode", new Dictionary<string, string> { ["Code"] = Totp.StaleCode(key!) });

        Assert.Contains("temporarily locked", await last.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        // Locked: even the right code does not help now.
        var right = await client.SubmitFormAsync(codePage, "/Account/LoginWithCode", new Dictionary<string, string> { ["Code"] = Totp.Code(key!) });
        Assert.Equal(HttpStatusCode.OK, right.StatusCode);
    }

    [Fact]
    public async Task A_recovery_code_signs_in_once()
    {
        var (email, password, _) = await factory.CreateAdminAsync();
        var codes = await factory.WithServiceAsync<UserManager<AppUser>, List<string>>(async users =>
            [.. (await users.GenerateNewTwoFactorRecoveryCodesAsync((await users.FindByEmailAsync(email))!, 10))!]);

        var first = await SignInWithRecoveryCodeAsync(email, password, codes[0]);
        var again = await SignInWithRecoveryCodeAsync(email, password, codes[0]);

        Assert.Equal("/Admin", first.Headers.Location?.OriginalString);
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        Assert.Contains("The code is not valid.", await again.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal(9, await factory.WithServiceAsync<UserManager<AppUser>, int>(async users =>
            await users.CountRecoveryCodesAsync((await users.FindByEmailAsync(email))!)));
    }

    [Fact]
    public async Task While_locked_out_even_a_right_recovery_code_does_not_help()
    {
        var (email, password, _) = await factory.CreateAdminAsync();
        var codes = await factory.WithServiceAsync<UserManager<AppUser>, List<string>>(async users =>
            [.. (await users.GenerateNewTwoFactorRecoveryCodesAsync((await users.FindByEmailAsync(email))!, 10))!]);
        using var client = factory.CreateClientWithoutRedirects();
        await client.LoginAsync(email, password);
        for (var i = 0; i < 5; i++)
            await client.SubmitFormAsync("/Account/LoginWithRecoveryCode", new Dictionary<string, string> { ["Code"] = "WRONG-CODE1" });

        var right = await client.SubmitFormAsync("/Account/LoginWithRecoveryCode", new Dictionary<string, string> { ["Code"] = codes[0] });

        Assert.Equal(HttpStatusCode.OK, right.StatusCode);
        Assert.Contains("temporarily locked", await right.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        // Not used up: it works once the lockout is over.
        Assert.Equal(10, await factory.WithServiceAsync<UserManager<AppUser>, int>(async users =>
            await users.CountRecoveryCodesAsync((await users.FindByEmailAsync(email))!)));
    }

    [Fact]
    public async Task The_second_factor_survives_the_security_stamp_check()
    {
        // The check runs on every request here (default: every 5 minutes) and builds the principal anew; without
        // carrying "amr" over, the admin would be sent to the set-up page after the first check.
        await using var strict = factory.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
            services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.Zero)));
        using var client = strict.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = EShopWebApplicationFactory.BaseAddress,
        });
        var (email, password, key) = await factory.CreateAdminAsync();
        await client.LoginWithCodeAsync(email, password, key!);

        for (var i = 0; i < 3; i++)
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/Admin/Products")).StatusCode);
    }

    [Fact]
    public async Task Resetting_the_authenticator_asks_for_a_new_set_up()
    {
        var (email, password, key) = await factory.CreateAdminAsync();
        using var client = factory.CreateClientWithoutRedirects();
        await client.LoginWithCodeAsync(email, password, key!);

        var reset = await client.SubmitFormAsync("/Admin/TwoFactor", "/Admin/TwoFactor/Reset", new Dictionary<string, string>());

        Assert.Equal(HttpStatusCode.Redirect, reset.StatusCode);
        Assert.False(await TwoFactorEnabledAsync(email));
        Assert.Equal("/Admin/TwoFactor", (await client.GetAsync("/Admin/Products")).Headers.Location?.OriginalString);
        var newKey = KeyOn(await client.GetStringAsync("/Admin/TwoFactor"));
        Assert.NotEqual(key, newKey);
        Assert.Contains(await EventsAsync(email), e => e.Action == AuditAction.TwoFactorReset);
    }

    [Fact]
    public async Task New_recovery_codes_replace_the_old_ones()
    {
        var (email, password, key) = await factory.CreateAdminAsync();
        using var client = factory.CreateClientWithoutRedirects();
        await client.LoginWithCodeAsync(email, password, key!);

        var renewed = await client.SubmitFormAsync("/Admin/TwoFactor", "/Admin/TwoFactor/RenewRecoveryCodes", new Dictionary<string, string>());

        Assert.Equal(10, RecoveryCodesOn(await renewed.Content.ReadAsStringAsync()).Count);
        Assert.Contains(await EventsAsync(email), e => e.Action == AuditAction.RecoveryCodesRenewed);
    }

    [Fact]
    public async Task Customers_are_not_asked_for_a_code()
    {
        var customer = await factory.RegisterCustomerAsync();
        using var client = factory.CreateClientWithoutRedirects();

        var login = await client.LoginAsync(customer.Email, customer.Password);

        Assert.Equal("/", login.Headers.Location?.OriginalString);
    }

    private async Task<HttpResponseMessage> SignInWithRecoveryCodeAsync(string email, string password, string code)
    {
        using var client = factory.CreateClientWithoutRedirects();
        await client.LoginAsync(email, password);
        return await client.SubmitFormAsync("/Account/LoginWithRecoveryCode", new Dictionary<string, string> { ["Code"] = code });
    }

    /// <summary>The key as the set-up page shows it ("abcd efgh …"), back in Identity's form.</summary>
    private static string KeyOn(string page)
    {
        var match = SharedKeyRegex().Match(page);
        Assert.True(match.Success, "The set-up page shows no key.");
        return match.Groups[1].Value.Replace(" ", "", StringComparison.Ordinal).ToUpperInvariant();
    }

    private static List<string> RecoveryCodesOn(string page) =>
        [.. RecoveryCodeRegex().Matches(page).Select(m => m.Groups[1].Value)];

    private Task<string> AuthenticatorKeyOfAsync(string email) =>
        factory.WithServiceAsync<UserManager<AppUser>, string>(async users =>
            (await users.GetAuthenticatorKeyAsync((await users.FindByEmailAsync(email))!))!);

    private Task<bool> TwoFactorEnabledAsync(string email) =>
        factory.WithServiceAsync<UserManager<AppUser>, bool>(async users =>
            await users.GetTwoFactorEnabledAsync((await users.FindByEmailAsync(email))!));

    private async Task<List<AuditEntry>> EventsAsync(string email)
    {
        var userId = Guid.Parse(await factory.WithServiceAsync<UserManager<AppUser>, string>(async users => (await users.FindByEmailAsync(email))!.Id));
        return await factory.WithServiceAsync<AppDbContext, List<AuditEntry>>(db =>
            db.Set<AuditEntry>().Where(e => e.EntityType == "User" && e.EntityId == userId).ToListAsync());
    }

    [GeneratedRegex(@"<code class=""d-block mt-1 fs-6"">([a-z0-9 ]+)</code>")]
    private static partial Regex SharedKeyRegex();

    [GeneratedRegex(@"<li class=""col""><code class=""fs-6"">([^<]+)</code></li>")]
    private static partial Regex RecoveryCodeRegex();
}
