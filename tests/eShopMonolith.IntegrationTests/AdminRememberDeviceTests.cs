using System.Net;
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
/// "Don't ask for a code on this device" (Phase 17): a browser that entered the code once and was told to remember it
/// signs in with the password alone – until 30 days pass, the devices are forgotten or the security stamp changes.
/// Every other browser still needs the code.
/// </summary>
[Collection(WebAppCollection.Name)]
public sealed class AdminRememberDeviceTests(EShopWebApplicationFactory factory)
{
    private const string CodePage = "/Account/LoginWithCode";
    private const string RememberCookie = "Identity.TwoFactorRememberMe";

    [Fact]
    public async Task A_remembered_device_signs_in_with_the_password_alone()
    {
        var (email, password, key) = await factory.CreateAdminAsync();
        using var client = factory.CreateClientWithoutRedirects();
        await client.LoginWithCodeAsync(email, password, key!, rememberDevice: true);
        await LogOutAsync(client);

        var again = await client.LoginAsync(email, password);

        // No code page – and the admin area opens (not the set-up page, which a plain "pwd" session would be sent to).
        Assert.Equal("/Admin", again.Headers.Location?.OriginalString);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/Admin/Products")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/Admin/TwoFactor")).StatusCode);
        Assert.Contains(await EventsAsync(email), e => e.Action == AuditAction.TwoFactorDeviceRemembered && e.ActorKind == AuditActorKind.Admin);
    }

    [Fact]
    public async Task Without_the_tick_the_next_sign_in_asks_for_the_code_again()
    {
        var (email, password, key) = await factory.CreateAdminAsync();
        using var client = factory.CreateClientWithoutRedirects();
        var codeStep = await client.LoginWithCodeAsync(email, password, key!);
        await LogOutAsync(client);

        var again = await client.LoginAsync(email, password);

        Assert.DoesNotContain(SetCookies(codeStep), c => c.StartsWith(RememberCookie, StringComparison.Ordinal));
        Assert.StartsWith(CodePage, again.Headers.Location?.OriginalString);
        Assert.DoesNotContain(await EventsAsync(email), e => e.Action == AuditAction.TwoFactorDeviceRemembered);
    }

    [Fact]
    public async Task Another_device_still_needs_the_code()
    {
        var (email, password, key) = await factory.CreateAdminAsync();
        using var remembered = factory.CreateClientWithoutRedirects();
        await remembered.LoginWithCodeAsync(email, password, key!, rememberDevice: true);

        using var other = factory.CreateClientWithoutRedirects();
        var login = await other.LoginAsync(email, password);

        Assert.StartsWith(CodePage, login.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task A_recovery_code_never_remembers_the_device()
    {
        var (email, password, _) = await factory.CreateAdminAsync();
        var codes = await factory.WithServiceAsync<UserManager<AppUser>, List<string>>(async users =>
            [.. (await users.GenerateNewTwoFactorRecoveryCodesAsync((await users.FindByEmailAsync(email))!, 10))!]);
        using var client = factory.CreateClientWithoutRedirects();
        await client.LoginAsync(email, password);
        var recovery = await client.SubmitFormAsync("/Account/LoginWithRecoveryCode",
            new Dictionary<string, string> { ["Code"] = codes[0], ["RememberDevice"] = "true" });
        Assert.Equal("/Admin", recovery.Headers.Location?.OriginalString);
        await LogOutAsync(client);

        var again = await client.LoginAsync(email, password);

        Assert.StartsWith(CodePage, again.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task The_remember_cookie_lasts_30_days_and_is_protected_like_the_sign_in_cookie()
    {
        var (email, password, key) = await factory.CreateAdminAsync();
        using var client = factory.CreateClientWithoutRedirects();
        var before = DateTimeOffset.UtcNow;

        var codeStep = await client.LoginWithCodeAsync(email, password, key!, rememberDevice: true);

        var cookie = Assert.Single(SetCookies(codeStep), c => c.StartsWith(RememberCookie + "=", StringComparison.Ordinal));
        Assert.Contains("; httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("; samesite=lax", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("; secure", cookie, StringComparison.OrdinalIgnoreCase);
        var expires = DateTimeOffset.Parse(
            cookie.Split(';').Select(p => p.Trim()).Single(p => p.StartsWith("expires=", StringComparison.OrdinalIgnoreCase))["expires=".Length..],
            System.Globalization.CultureInfo.InvariantCulture);
        Assert.InRange(expires, before.AddDays(30).AddMinutes(-1), DateTimeOffset.UtcNow.AddDays(30).AddMinutes(1));
    }

    [Fact]
    public async Task A_remembered_session_survives_the_security_stamp_check()
    {
        // The check runs on every request here and builds the principal anew: the "remembered device" mark must be
        // carried over like "mfa", or the admin would be sent to the set-up page (and signed out) after the first check.
        await using var strict = factory.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
            services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.Zero)));
        using var client = strict.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = EShopWebApplicationFactory.BaseAddress,
        });
        var (email, password, key) = await factory.CreateAdminAsync();
        await client.LoginWithCodeAsync(email, password, key!, rememberDevice: true);
        await LogOutAsync(client);
        Assert.Equal("/Admin", (await client.LoginAsync(email, password)).Headers.Location?.OriginalString);

        for (var i = 0; i < 3; i++)
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/Admin/Products")).StatusCode);
    }

    [Fact]
    public async Task Forgetting_the_devices_brings_the_code_back_everywhere_at_once()
    {
        var (email, password, key) = await factory.CreateAdminAsync();
        using var here = factory.CreateClientWithoutRedirects();
        using var elsewhere = factory.CreateClientWithoutRedirects();
        await here.LoginWithCodeAsync(email, password, key!, rememberDevice: true);
        await elsewhere.LoginWithCodeAsync(email, password, key!, rememberDevice: true);

        var forget = await here.SubmitFormAsync("/Admin/TwoFactor", "/Admin/TwoFactor/ForgetDevices", new Dictionary<string, string>());

        Assert.Equal("/Admin/TwoFactor", forget.Headers.Location?.OriginalString);
        // This session stays signed in …
        Assert.Equal(HttpStatusCode.OK, (await here.GetAsync("/Admin/Products")).StatusCode);
        // … but the other browser's remember cookie – made seconds ago, so Identity's own stamp check (every 5 minutes)
        // has not looked at it yet – no longer skips the code.
        Assert.StartsWith(CodePage, (await elsewhere.LoginAsync(email, password)).Headers.Location?.OriginalString);
        await LogOutAsync(here);
        Assert.StartsWith(CodePage, (await here.LoginAsync(email, password)).Headers.Location?.OriginalString);
        Assert.Contains(await EventsAsync(email), e => e.Action == AuditAction.TwoFactorDevicesForgotten && e.ActorKind == AuditActorKind.Admin);
    }

    [Fact]
    public async Task Changing_the_password_forgets_the_devices()
    {
        var (email, password, key) = await factory.CreateAdminAsync();
        var newPassword = $"Bb2@{Guid.NewGuid():N}";
        using var client = factory.CreateClientWithoutRedirects();
        await client.LoginWithCodeAsync(email, password, key!, rememberDevice: true);

        var change = await client.SubmitFormAsync("/Admin/Account/ChangePassword", new Dictionary<string, string>
        {
            ["CurrentPassword"] = password,
            ["NewPassword"] = newPassword,
            ["ConfirmNewPassword"] = newPassword,
        });
        Assert.Equal(HttpStatusCode.Redirect, change.StatusCode);
        await LogOutAsync(client);

        var again = await client.LoginAsync(email, newPassword);

        Assert.StartsWith(CodePage, again.Headers.Location?.OriginalString);
    }

    private static Task<HttpResponseMessage> LogOutAsync(HttpClient client) =>
        client.SubmitFormAsync("/Admin/Dashboard", "/Account/Logout", new Dictionary<string, string>());

    private static IEnumerable<string> SetCookies(HttpResponseMessage response) =>
        response.Headers.TryGetValues("Set-Cookie", out var cookies) ? cookies : [];

    private async Task<List<AuditEntry>> EventsAsync(string email)
    {
        var userId = Guid.Parse(await factory.WithServiceAsync<UserManager<AppUser>, string>(async users => (await users.FindByEmailAsync(email))!.Id));
        return await factory.WithServiceAsync<AppDbContext, List<AuditEntry>>(db =>
            db.Set<AuditEntry>().Where(e => e.EntityType == "User" && e.EntityId == userId).ToListAsync());
    }
}
