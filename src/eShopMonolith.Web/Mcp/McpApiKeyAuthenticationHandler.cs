using System.Security.Claims;
using System.Text.Encodings.Web;
using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Domain.Constants;
using eShopMonolith.Web.Options;
using eShopMonolith.Web.Security;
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

        if (!SecretComparer.Matches(presentedKey, options.ApiKey!))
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
                // The key may do everything, as before Phase 22: both scopes.
                new Claim(McpAccess.ScopeClaimType, McpAccess.ReadScope),
                new Claim(McpAccess.ScopeClaimType, McpAccess.WriteScope),
            ],
            authenticationType: SchemeName);

        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName));
    }

    /// <summary>
    /// A bare 401 – no body, no redirect to a login page. The <c>WWW-Authenticate</c> header comes from the OAuth scheme,
    /// challenged after this one (Phase 22): it points the client to the protected resource metadata, and one header
    /// is what a client expects.
    /// </summary>
    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Response.StatusCode = StatusCodes.Status401Unauthorized;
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
}
