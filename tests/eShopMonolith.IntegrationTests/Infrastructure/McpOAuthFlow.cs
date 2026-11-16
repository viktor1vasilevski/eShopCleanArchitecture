using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using eShopMonolith.Application.Constants;
using Microsoft.AspNetCore.Mvc.Testing;
using ModelContextProtocol.Client;

namespace eShopMonolith.IntegrationTests.Infrastructure;

/// <summary>
/// What Claude does to reach <c>/mcp</c> (Phase 22) – the consent page, "Allow", the code exchanged with PKCE, the MCP
/// client with the token. Shared by <c>McpOAuthTests</c> (which tests the flow) and <c>McpTests</c> (which only needs a
/// token; since Phase 25 there is no other way in). Every method takes the host, so a test can use a host with changed
/// options.
/// </summary>
public static partial class McpOAuthFlow
{
    public static readonly Uri Resource = new(EShopWebApplicationFactory.BaseAddress, "mcp");
    public const string ClaudeCallback = McpAccess.ClaudeAiRedirectUri;

    public sealed record TokenResponse(string AccessToken, string? RefreshToken, int ExpiresIn);

    /// <summary>The seeded admin signs in on <paramref name="app"/>, connects Claude and gets an MCP client with the token.</summary>
    public static async Task<McpClient> ConnectAdminAsync(WebApplicationFactory<Program> app, EShopWebApplicationFactory shared, bool allowChanges = true)
    {
        using var admin = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = EShopWebApplicationFactory.BaseAddress });
        await admin.LoginWithCodeAsync(shared.AdminEmail, shared.AdminPassword, shared.AdminAuthenticatorKey);
        var tokens = await ConnectAsync(app, admin, allowChanges);
        return await McpClientAsync(app, tokens.AccessToken);
    }

    /// <summary>An access token of the seeded admin, for raw HTTP tests.</summary>
    public static async Task<string> AdminAccessTokenAsync(WebApplicationFactory<Program> app, EShopWebApplicationFactory shared)
    {
        using var admin = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = EShopWebApplicationFactory.BaseAddress });
        await admin.LoginWithCodeAsync(shared.AdminEmail, shared.AdminPassword, shared.AdminAuthenticatorKey);
        return (await ConnectAsync(app, admin, allowChanges: true)).AccessToken;
    }

    public static async Task<TokenResponse> ConnectAsync(WebApplicationFactory<Program> app, HttpClient signedInAdmin, bool allowChanges)
    {
        var pkce = Pkce.New();
        var code = await ApproveAsync(signedInAdmin, pkce.Challenge, allowChanges);
        var response = await RedeemAsync(app, code, pkce.Verifier);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return ReadTokens(await response.Content.ReadAsStringAsync());
    }

    /// <summary>The browser part: the consent page, "Allow", and the redirect back to Claude with the code.</summary>
    public static async Task<string> ApproveAsync(HttpClient signedInAdmin, string codeChallenge, bool allowChanges)
    {
        var consent = await signedInAdmin.GetAsync(AuthorizeUrl(codeChallenge));
        Assert.Equal(HttpStatusCode.OK, consent.StatusCode);
        var page = await consent.Content.ReadAsStringAsync();
        Assert.Contains("claude.ai", page, StringComparison.Ordinal); // the redirect host is shown

        var fields = HiddenInputRegex().Matches(page)
            .Select(m => new KeyValuePair<string, string>(WebUtility.HtmlDecode(m.Groups[1].Value), WebUtility.HtmlDecode(m.Groups[2].Value)))
            .ToList();
        fields.Add(new("__RequestVerificationToken", AntiForgeryRegex().Match(page).Groups[1].Value));
        fields.Add(new("decision", "approve"));
        if (allowChanges)
            fields.Add(new("allowChanges", "true"));

        var approved = await signedInAdmin.PostAsync("/connect/authorize", new FormUrlEncodedContent(fields));
        Assert.Equal(HttpStatusCode.Redirect, approved.StatusCode);
        var location = approved.Headers.Location!.OriginalString;
        Assert.StartsWith(ClaudeCallback, location, StringComparison.Ordinal);
        Assert.Contains("state=state-123", location, StringComparison.Ordinal);
        return Uri.UnescapeDataString(CodeRegex().Match(location).Groups[1].Value);
    }

    public static Task<HttpResponseMessage> RedeemAsync(WebApplicationFactory<Program> app, string code, string codeVerifier) =>
        PostTokenAsync(app, new()
        {
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["redirect_uri"] = ClaudeCallback,
            ["client_id"] = McpAccess.ClaudeAiClientId,
            ["code_verifier"] = codeVerifier,
            ["resource"] = Resource.AbsoluteUri,
        });

    public static async Task<TokenResponse> RefreshAsync(WebApplicationFactory<Program> app, string refreshToken)
    {
        var response = await PostTokenAsync(app, RefreshForm(refreshToken));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return ReadTokens(await response.Content.ReadAsStringAsync());
    }

    public static Dictionary<string, string> RefreshForm(string refreshToken) => new()
    {
        ["grant_type"] = "refresh_token",
        ["refresh_token"] = refreshToken,
        ["client_id"] = McpAccess.ClaudeAiClientId,
    };

    public static async Task<HttpResponseMessage> PostTokenAsync(WebApplicationFactory<Program> app, Dictionary<string, string> form)
    {
        // The token endpoint is called by Claude's servers, not the browser: no cookie, a form body.
        using var client = app.CreateClient(
            new WebApplicationFactoryClientOptions { AllowAutoRedirect = false, BaseAddress = EShopWebApplicationFactory.BaseAddress });
        return await client.PostAsync("/connect/token", new FormUrlEncodedContent(form));
    }

    public static string AuthorizeUrl(string codeChallenge, params (string Name, string Value)[] overrides)
    {
        var parameters = new Dictionary<string, string>
        {
            ["response_type"] = "code",
            ["client_id"] = McpAccess.ClaudeAiClientId,
            ["redirect_uri"] = ClaudeCallback,
            ["scope"] = $"{McpAccess.ReadScope} {McpAccess.WriteScope} offline_access",
            ["state"] = "state-123",
            ["code_challenge"] = codeChallenge,
            ["code_challenge_method"] = "S256",
            ["resource"] = Resource.AbsoluteUri,
        };
        foreach (var (name, value) in overrides)
            parameters[name] = value;

        return "/connect/authorize?" + string.Join('&', parameters.Select(p => $"{p.Key}={Uri.EscapeDataString(p.Value)}"));
    }

    /// <summary>The SDK's MCP client on <c>/mcp</c> of <paramref name="app"/>, with the token as bearer.</summary>
    public static async Task<McpClient> McpClientAsync(WebApplicationFactory<Program> app, string accessToken)
    {
        var http = app.CreateClient();
        var transport = new HttpClientTransport(
            new HttpClientTransportOptions
            {
                Endpoint = Resource,
                TransportMode = HttpTransportMode.StreamableHttp,
                AdditionalHeaders = new Dictionary<string, string> { ["Authorization"] = $"Bearer {accessToken}" },
            },
            http,
            loggerFactory: null,
            ownsHttpClient: true);
        return await McpClient.CreateAsync(transport);
    }

    /// <summary>The first message of every MCP conversation, as a raw HTTP request (for status code tests).</summary>
    public static HttpRequestMessage InitializeRequest(string? bearer = null)
    {
        const string body = """
            {"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"tests","version":"1.0"}}}
            """;
        var request = new HttpRequestMessage(HttpMethod.Post, "/mcp") { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.Accept.ParseAdd("text/event-stream");
        if (bearer is not null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        return request;
    }

    private static TokenResponse ReadTokens(string json)
    {
        var root = JsonDocument.Parse(json).RootElement;
        return new TokenResponse(
            root.GetProperty("access_token").GetString()!,
            root.TryGetProperty("refresh_token", out var refresh) ? refresh.GetString() : null,
            root.GetProperty("expires_in").GetInt32());
    }

    /// <summary>PKCE (RFC 7636): the client keeps the verifier and sends only its SHA-256 hash in the browser.</summary>
    public sealed record Pkce(string Verifier, string Challenge)
    {
        public static Pkce New()
        {
            var verifier = Base64Url(RandomNumberGenerator.GetBytes(32));
            return new Pkce(verifier, Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))));
        }

        private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }

    [GeneratedRegex("<input type=\"hidden\" name=\"([^\"]+)\" value=\"([^\"]*)\"")]
    private static partial Regex HiddenInputRegex();

    [GeneratedRegex("name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"")]
    private static partial Regex AntiForgeryRegex();

    [GeneratedRegex("[?&]code=([^&]+)")]
    private static partial Regex CodeRegex();
}
