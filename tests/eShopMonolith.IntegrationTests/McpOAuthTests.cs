using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Responses.Account;
using eShopMonolith.Infrastructure.Identity;
using eShopMonolith.IntegrationTests.Infrastructure;
using eShopMonolith.Web.Security;
using Pkce = eShopMonolith.IntegrationTests.Infrastructure.McpOAuthFlow.Pkce;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using OpenIddict.Server;

namespace eShopMonolith.IntegrationTests;

/// <summary>
/// Phase 22: OAuth 2.1 for the MCP endpoint, end to end over HTTP – the way Claude does it: a 401 with a pointer, the
/// metadata documents, the admin's consent (password + code), the code exchanged with PKCE, a short-lived token for
/// exactly this resource, scopes per tool, rotating refresh tokens, revoking.
/// </summary>
[Collection(WebAppCollection.Name)]
public sealed partial class McpOAuthTests(EShopWebApplicationFactory factory)
{
    // ---------------------------------------------------------------- discovery

    [Fact]
    public async Task An_unauthenticated_call_points_to_the_metadata_from_which_the_authorization_server_is_found()
    {
        using var client = factory.CreateClientWithoutRedirects();

        var unauthorized = await client.SendAsync(InitializeRequest());
        var pointer = ResourceMetadataUrl(unauthorized);
        var resourceMetadata = JsonDocument.Parse(await client.GetStringAsync(pointer)).RootElement;
        var issuer = resourceMetadata.GetProperty("authorization_servers")[0].GetString()!;
        var serverMetadata = JsonDocument.Parse(await client.GetStringAsync(new Uri(new Uri(issuer), ".well-known/oauth-authorization-server"))).RootElement;

        Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);
        // RFC 9728: the resource is the MCP URL exactly as entered in Claude.
        Assert.Equal(Resource.AbsoluteUri, resourceMetadata.GetProperty("resource").GetString());
        Assert.Equal(issuer, serverMetadata.GetProperty("issuer").GetString());
        Assert.EndsWith("/connect/authorize", serverMetadata.GetProperty("authorization_endpoint").GetString(), StringComparison.Ordinal);
        Assert.EndsWith("/connect/token", serverMetadata.GetProperty("token_endpoint").GetString(), StringComparison.Ordinal);
        Assert.Contains("S256", Strings(serverMetadata.GetProperty("code_challenge_methods_supported")));
        Assert.Contains(McpAccess.WriteScope, Strings(serverMetadata.GetProperty("scopes_supported")));
        // Pre-registered clients only: no open door for registering more.
        Assert.False(serverMetadata.TryGetProperty("registration_endpoint", out _));
    }

    // ---------------------------------------------------------------- the flow

    [Fact]
    public async Task The_admin_approves_and_Claude_calls_tools_with_the_token()
    {
        using var admin = await factory.CreateAdminClientAsync();

        var tokens = await ConnectAsync(admin, allowChanges: true);
        await using var mcp = await McpClientAsync(tokens.AccessToken);

        Assert.NotEqual(true, (await mcp.CallToolAsync("ListCategories", new Dictionary<string, object?>())).IsError);
        var created = await mcp.CallToolAsync("CreateCategory", new Dictionary<string, object?> { ["name"] = CatalogTestData.Unique("By OAuth") });
        Assert.NotEqual(true, created.IsError);
        Assert.InRange(tokens.ExpiresIn, 1, 15 * 60);
        Assert.NotNull(tokens.RefreshToken);
    }

    [Fact]
    public async Task A_read_only_connection_may_read_but_not_change()
    {
        using var admin = await factory.CreateAdminClientAsync();

        var tokens = await ConnectAsync(admin, allowChanges: false);
        await using var mcp = await McpClientAsync(tokens.AccessToken);

        Assert.NotEqual(true, (await mcp.CallToolAsync("ListProducts", new Dictionary<string, object?>())).IsError);
        var refused = await mcp.CallToolAsync("CreateCategory", new Dictionary<string, object?> { ["name"] = CatalogTestData.Unique("Refused") });
        Assert.True(refused.IsError);
        Assert.Contains("Mcp.ScopeMissing", Assert.IsType<TextContentBlock>(Assert.Single(refused.Content)).Text, StringComparison.Ordinal);
    }

    // Phase 24: a browser applies form-action to the redirect after "Allow" – the test client does not, so the policy
    // itself is asserted. Without the app's origin there, Chrome blocks the code on its way to Claude.
    [Theory]
    [InlineData(McpAccess.ClaudeAiClientId, McpAccess.ClaudeAiRedirectUri, "https://claude.ai")]
    [InlineData(McpAccess.ClaudeCodeClientId, "http://localhost:33418/callback", "http://localhost:33418")]
    public async Task The_consent_page_lets_its_form_lead_to_the_registered_app_and_nowhere_else(
        string clientId, string redirectUri, string origin)
    {
        using var admin = await factory.CreateAdminClientAsync();

        var consent = await admin.GetAsync(AuthorizeUrl(Pkce.New().Challenge, ("client_id", clientId), ("redirect_uri", redirectUri)));
        var home = await admin.GetAsync("/");

        Assert.Equal(HttpStatusCode.OK, consent.StatusCode);
        // Exactly the normal policy with one origin added to form-action – nothing else is widened.
        var expected = SecurityHeaders.ContentSecurityPolicy.Replace(
            "form-action 'self';", $"form-action 'self' {origin};", StringComparison.Ordinal);
        Assert.Equal(expected, string.Join(", ", consent.Headers.GetValues("Content-Security-Policy")));
        // Any other page of the same session keeps the strict policy.
        Assert.Equal(SecurityHeaders.ContentSecurityPolicy, string.Join(", ", home.Headers.GetValues("Content-Security-Policy")));
    }

    [Fact]
    public async Task Somebody_not_signed_in_is_sent_to_the_sign_in_page_and_back()
    {
        using var anonymous = factory.CreateClientWithoutRedirects();

        var response = await anonymous.GetAsync(AuthorizeUrl(Pkce.New().Challenge));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location!.OriginalString;
        Assert.Contains("/Account/Login", location, StringComparison.Ordinal);
        Assert.Contains(Uri.EscapeDataString("/connect/authorize"), location, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_customer_cannot_connect_an_app()
    {
        var customer = await factory.RegisterCustomerAsync();
        using var client = customer.Client;

        var response = await client.GetAsync(AuthorizeUrl(Pkce.New().Challenge));

        // OAuth's answer goes back to the app: access_denied, no code.
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var location = response.Headers.Location!.OriginalString;
        Assert.StartsWith(ClaudeCallback, location, StringComparison.Ordinal);
        Assert.Contains("error=access_denied", location, StringComparison.Ordinal);
        Assert.DoesNotContain("code=", location, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_wrong_code_verifier_gets_no_token()
    {
        using var admin = await factory.CreateAdminClientAsync();
        var pkce = Pkce.New();
        var code = await ApproveAsync(admin, pkce.Challenge, allowChanges: true);

        var response = await RedeemAsync(code, Pkce.New().Verifier);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("invalid_grant", JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("error").GetString());
    }

    [Theory]
    [InlineData("redirect_uri", "https://evil.example/callback")]
    [InlineData("resource", "https://evil.example/mcp")]
    public async Task A_redirect_or_resource_that_is_not_registered_is_refused(string parameter, string value)
    {
        using var admin = await factory.CreateAdminClientAsync();

        var response = await admin.GetAsync(AuthorizeUrl(Pkce.New().Challenge, (parameter, value)));

        // Never a code, and never a redirect to a host that was not registered.
        Assert.False(response.StatusCode == HttpStatusCode.Redirect
            && response.Headers.Location!.OriginalString.Contains("code=", StringComparison.Ordinal));
        Assert.False(response.Headers.Location?.Host == "evil.example");
    }

    // ---------------------------------------------------------------- refresh, revoke, admin gone

    [Fact]
    public async Task A_refresh_rotates_and_a_lost_answer_may_be_retried_within_the_leeway()
    {
        using var admin = await factory.CreateAdminClientAsync();
        var first = await ConnectAsync(admin, allowChanges: true);

        var second = await RefreshAsync(first.RefreshToken!);
        // Claude did not get the answer and tries again with the old token, a moment later: still fine (30 s leeway).
        var retried = await PostTokenAsync(RefreshForm(first.RefreshToken!));

        Assert.NotNull(second.RefreshToken);
        Assert.NotEqual(first.RefreshToken, second.RefreshToken);
        Assert.Equal(HttpStatusCode.OK, retried.StatusCode);
    }

    [Fact]
    public async Task After_the_leeway_a_reused_refresh_token_is_refused_and_ends_the_whole_connection()
    {
        // The leeway set to zero for this host only: "after 30 seconds" without waiting 30 seconds.
        await using var app = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.PostConfigure<OpenIddictServerOptions>(o => o.RefreshTokenReuseLeeway = TimeSpan.Zero)));
        using var admin = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = EShopWebApplicationFactory.BaseAddress });
        await admin.LoginWithCodeAsync(factory.AdminEmail, factory.AdminPassword, factory.AdminAuthenticatorKey);
        var first = await ConnectAsync(admin, allowChanges: true, app);
        var second = await RefreshAsync(first.RefreshToken!, app);

        // A copy of the old refresh token used again – e.g. stolen: refused, and the chain is revoked.
        var reused = await PostTokenAsync(RefreshForm(first.RefreshToken!), app);
        var legitimate = await PostTokenAsync(RefreshForm(second.RefreshToken!), app);

        Assert.Equal(HttpStatusCode.BadRequest, reused.StatusCode);
        Assert.Equal("invalid_grant", JsonDocument.Parse(await reused.Content.ReadAsStringAsync()).RootElement.GetProperty("error").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, legitimate.StatusCode);
    }

    [Fact]
    public async Task A_revoked_connection_is_refused_at_its_next_call_and_is_gone_from_the_list()
    {
        using var admin = await factory.CreateAdminClientAsync();
        var tokens = await ConnectAsync(admin, allowChanges: true);
        var adminId = await AdminIdAsync(factory.AdminEmail);
        var connection = (await factory.WithServiceAsync<IMcpConnections, IReadOnlyList<ConnectedAppResponse>>(c => c.ListAsync(adminId)))
            .First(c => c.ClientName.StartsWith("Claude", StringComparison.Ordinal));
        using var before = factory.CreateClientWithoutRedirects();
        Assert.Equal(HttpStatusCode.OK, (await before.SendAsync(InitializeRequest(tokens.AccessToken))).StatusCode);

        // Through the admin page, as the owner would.
        var revoke = await admin.SubmitFormAsync("/Admin/ConnectedApps", $"/Admin/ConnectedApps/Revoke/{connection.Id}", new Dictionary<string, string>());

        using var after = factory.CreateClientWithoutRedirects();
        Assert.Equal(HttpStatusCode.Redirect, revoke.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await after.SendAsync(InitializeRequest(tokens.AccessToken))).StatusCode);
        Assert.DoesNotContain(
            await factory.WithServiceAsync<IMcpConnections, IReadOnlyList<ConnectedAppResponse>>(c => c.ListAsync(adminId)),
            c => c.Id == connection.Id);
    }

    [Fact]
    public async Task A_valid_token_stops_working_when_its_admin_turns_two_factor_off()
    {
        var (email, password, key) = await factory.CreateAdminAsync();
        using var admin = factory.CreateClientWithoutRedirects();
        await admin.LoginWithCodeAsync(email, password, key!);
        var tokens = await ConnectAsync(admin, allowChanges: true);

        await factory.WithServiceAsync<UserManager<AppUser>, IdentityResult>(async users =>
            await users.SetTwoFactorEnabledAsync((await users.FindByEmailAsync(email))!, false));

        using var client = factory.CreateClientWithoutRedirects();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(InitializeRequest(tokens.AccessToken))).StatusCode);
    }

    // ---------------------------------------------------------------- one connection per app (Phase 25)

    [Fact]
    public async Task Allow_again_with_the_same_rights_reuses_the_connection()
    {
        // On 2026-11-16 claude.ai's first attempts never redeemed their codes, and every "Allow" left a row behind.
        var (email, password, key) = await factory.CreateAdminAsync();
        using var admin = factory.CreateClientWithoutRedirects();
        await admin.LoginWithCodeAsync(email, password, key!);

        var first = await ConnectAsync(admin, allowChanges: true);
        var second = await ConnectAsync(admin, allowChanges: true);

        Assert.Single(await ConnectionsOfAsync(email));
        using var client = factory.CreateClientWithoutRedirects();
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(InitializeRequest(first.AccessToken))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(InitializeRequest(second.AccessToken))).StatusCode);
    }

    [Fact]
    public async Task Allow_again_with_other_rights_replaces_the_connection_and_ends_the_old_tokens()
    {
        var (email, password, key) = await factory.CreateAdminAsync();
        using var admin = factory.CreateClientWithoutRedirects();
        await admin.LoginWithCodeAsync(email, password, key!);

        var readOnly = await ConnectAsync(admin, allowChanges: false);
        var withChanges = await ConnectAsync(admin, allowChanges: true);

        var connection = Assert.Single(await ConnectionsOfAsync(email));
        Assert.Contains(McpAccess.WriteScope, connection.Scopes);
        using var client = factory.CreateClientWithoutRedirects();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(InitializeRequest(readOnly.AccessToken))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(InitializeRequest(withChanges.AccessToken))).StatusCode);
    }

    // ---------------------------------------------------------------- no secrets in the logs (Phase 25)

    [Fact]
    public async Task A_whole_connection_logs_neither_the_code_nor_the_tokens()
    {
        // OpenIddict logs every request and response at Information – with the code, the tokens and the form fields.
        // Its category is set to Warning.
        using var admin = await factory.CreateAdminClientAsync();
        var pkce = Pkce.New();
        var code = await ApproveAsync(admin, pkce.Challenge, allowChanges: true);
        var redeemed = await RedeemAsync(code, pkce.Verifier);
        var accessToken = JsonDocument.Parse(await redeemed.Content.ReadAsStringAsync()).RootElement.GetProperty("access_token").GetString()!;
        await using (var mcp = await McpClientAsync(accessToken))
            await mcp.ListToolsAsync();

        var entries = factory.Logs.Entries;
        Assert.DoesNotContain(entries, e => e.Message.Contains(code, StringComparison.Ordinal));
        Assert.DoesNotContain(entries, e => e.Message.Contains(accessToken, StringComparison.Ordinal));
        Assert.DoesNotContain(entries, e => e.Message.Contains("__RequestVerificationToken", StringComparison.Ordinal));
        Assert.DoesNotContain(entries, e => e.Category.StartsWith("OpenIddict", StringComparison.Ordinal) && e.Level < LogLevel.Warning);
    }

    private async Task<IReadOnlyList<ConnectedAppResponse>> ConnectionsOfAsync(string email)
    {
        var userId = await AdminIdAsync(email);
        return await factory.WithServiceAsync<IMcpConnections, IReadOnlyList<ConnectedAppResponse>>(c => c.ListAsync(userId));
    }

    // ---------------------------------------------------------------- helpers: what Claude does (McpOAuthFlow)

    private const string ClaudeCallback = McpOAuthFlow.ClaudeCallback;
    private static readonly Uri Resource = McpOAuthFlow.Resource;

    /// <param name="app">Another host of the same app (e.g. with a changed option); the shared one when <c>null</c>.</param>
    private Task<McpOAuthFlow.TokenResponse> ConnectAsync(HttpClient signedInAdmin, bool allowChanges, WebApplicationFactory<Program>? app = null) =>
        McpOAuthFlow.ConnectAsync(app ?? factory, signedInAdmin, allowChanges);

    private static Task<string> ApproveAsync(HttpClient signedInAdmin, string codeChallenge, bool allowChanges) =>
        McpOAuthFlow.ApproveAsync(signedInAdmin, codeChallenge, allowChanges);

    private Task<HttpResponseMessage> RedeemAsync(string code, string codeVerifier) =>
        McpOAuthFlow.RedeemAsync(factory, code, codeVerifier);

    private Task<McpOAuthFlow.TokenResponse> RefreshAsync(string refreshToken, WebApplicationFactory<Program>? app = null) =>
        McpOAuthFlow.RefreshAsync(app ?? factory, refreshToken);

    private static Dictionary<string, string> RefreshForm(string refreshToken) => McpOAuthFlow.RefreshForm(refreshToken);

    private Task<HttpResponseMessage> PostTokenAsync(Dictionary<string, string> form, WebApplicationFactory<Program>? app = null) =>
        McpOAuthFlow.PostTokenAsync(app ?? factory, form);

    private static string AuthorizeUrl(string codeChallenge, params (string Name, string Value)[] overrides) =>
        McpOAuthFlow.AuthorizeUrl(codeChallenge, overrides);

    private Task<McpClient> McpClientAsync(string accessToken) => McpOAuthFlow.McpClientAsync(factory, accessToken);

    private static HttpRequestMessage InitializeRequest(string? bearer = null) => McpOAuthFlow.InitializeRequest(bearer);

    private static Uri ResourceMetadataUrl(HttpResponseMessage unauthorized)
    {
        var header = Assert.Single(unauthorized.Headers.WwwAuthenticate, h => h.Scheme == "Bearer");
        return new Uri(ResourceMetadataRegex().Match(header.Parameter!).Groups[1].Value);
    }

    private Task<string> AdminIdAsync(string email) =>
        factory.WithServiceAsync<UserManager<AppUser>, string>(async users => (await users.FindByEmailAsync(email))!.Id);

    private static IEnumerable<string> Strings(JsonElement array) => array.EnumerateArray().Select(e => e.GetString()!);

    [GeneratedRegex("resource_metadata=\"([^\"]+)\"")]
    private static partial Regex ResourceMetadataRegex();
}
