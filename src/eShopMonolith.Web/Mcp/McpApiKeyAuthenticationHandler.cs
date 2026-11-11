using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Domain.Constants;
using eShopMonolith.Web.Options;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;

namespace eShopMonolith.Web.Mcp;

/// <summary>
/// Authentication scheme <see cref="SchemeName"/>: a request with the configured API key is the configured admin.
/// <para>
/// It is <b>not</b> the default scheme (that stays the Identity cookie). Only the <c>/mcp</c> endpoint names it in its
/// authorization policy, so the key opens nothing else – an admin page still wants the cookie.
/// </para>
/// </summary>
public sealed class McpApiKeyAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> schemeOptions,
    ILoggerFactory loggerFactory,
    UrlEncoder encoder,
    IOptions<McpOptions> mcpOptions,
    IAdminLookup adminLookup)
    : AuthenticationHandler<AuthenticationSchemeOptions>(schemeOptions, loggerFactory, encoder)
{
    public const string SchemeName = "McpApiKey";
    public const string ApiKeyHeader = "X-Api-Key";

    /// <summary>Claim that tells "admin through MCP" from "admin in the browser" (for a later audit trail).</summary>
    public const string AuthMethodClaim = "auth_method";
    public const string AuthMethodValue = "mcp";

    private const string BearerPrefix = "Bearer ";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var options = mcpOptions.Value;
        if (!options.IsEnabled)
            return AuthenticateResult.NoResult();

        if (ReadPresentedKey() is not { } presentedKey)
            return AuthenticateResult.NoResult(); // no key at all: the challenge answers 401

        if (!KeysMatch(presentedKey, options.ApiKey!))
        {
            McpLog.InvalidApiKey(Logger);
            return AuthenticateResult.Fail("Invalid API key.");
        }

        // The key is right. Who are we? Asked on every request, so removing the admin closes the endpoint at once.
        var userId = await adminLookup.FindAdminUserIdAsync(options.AdminUserEmail!, Context.RequestAborted);
        if (userId is null)
        {
            McpLog.AdminNotFound(Logger);
            return AuthenticateResult.Fail("The configured admin user is not available.");
        }

        var identity = new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, userId),
                new Claim(ClaimTypes.Role, Roles.Admin),
                new Claim(AuthMethodClaim, AuthMethodValue),
            ],
            authenticationType: SchemeName);

        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName));
    }

    /// <summary>401 with the standard hint which kind of credentials is expected. No body, no redirect to a login page.</summary>
    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Response.StatusCode = StatusCodes.Status401Unauthorized;
        Response.Headers.WWWAuthenticate = "Bearer";
        return Task.CompletedTask;
    }

    /// <summary><c>Authorization: Bearer &lt;key&gt;</c> first, then <c>X-Api-Key: &lt;key&gt;</c>.</summary>
    private string? ReadPresentedKey()
    {
        string? authorization = Request.Headers[HeaderNames.Authorization];
        if (authorization?.StartsWith(BearerPrefix, StringComparison.OrdinalIgnoreCase) == true
            && authorization[BearerPrefix.Length..].Trim() is { Length: > 0 } bearer)
        {
            return bearer;
        }

        string? header = Request.Headers[ApiKeyHeader];
        return string.IsNullOrWhiteSpace(header) ? null : header.Trim();
    }

    /// <summary>
    /// Constant-time comparison. A plain <c>==</c> stops at the first different character, so the response time would
    /// tell an attacker how many leading characters are right. Both keys are hashed first: the hashes have the same
    /// length whatever was sent, so not even the key's length leaks, and <c>FixedTimeEquals</c> always looks at
    /// every byte.
    /// </summary>
    internal static bool KeysMatch(string presented, string expected) =>
        CryptographicOperations.FixedTimeEquals(
            SHA256.HashData(Encoding.UTF8.GetBytes(presented)),
            SHA256.HashData(Encoding.UTF8.GetBytes(expected)));
}
