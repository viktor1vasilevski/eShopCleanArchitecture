using System.Security.Claims;
using System.Text.Encodings.Web;
using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Domain.Constants;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using OpenIddict.Abstractions;
using OpenIddict.Validation.AspNetCore;

namespace eShopMonolith.Web.Mcp.OAuth;

/// <summary>
/// Authentication scheme <see cref="SchemeName"/> for <c>/mcp</c> (Phase 22): a request with a valid OAuth access token
/// is the admin who approved it. OpenIddict's validation checks the token – issued by this app, for this resource
/// (audience), not expired, its authorization not revoked. This handler then asks Identity whether the user is
/// <b>still</b> an admin with two-factor sign-in, and builds the principal: admin role, the <c>auth_method = mcp</c>
/// claim the audit trail reads, and one claim per granted scope. Since Phase 25 it is the only way into <c>/mcp</c>.
/// <para>
/// Its challenge is forwarded to the MCP SDK's handler, which answers <c>401</c> with
/// <c>WWW-Authenticate: Bearer resource_metadata="…"</c> – the pointer a client follows to find the authorization server.
/// </para>
/// </summary>
public sealed class McpOAuthAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> schemeOptions,
    ILoggerFactory loggerFactory,
    UrlEncoder encoder,
    IAdminLookup adminLookup)
    : AuthenticationHandler<AuthenticationSchemeOptions>(schemeOptions, loggerFactory, encoder)
{
    public const string SchemeName = "McpOAuth";

    /// <summary>The claim that tells "admin through MCP" from "admin in the browser" (read by the audit trail).</summary>
    public const string AuthMethodClaim = "auth_method";
    public const string AuthMethodValue = "mcp";

    private const string BearerPrefix = "Bearer ";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        // Only a bearer token can be an OAuth token (an X-Api-Key header is the other scheme's).
        string? authorization = Request.Headers[HeaderNames.Authorization];
        if (authorization?.StartsWith(BearerPrefix, StringComparison.OrdinalIgnoreCase) != true)
            return AuthenticateResult.NoResult();

        var validated = await Context.AuthenticateAsync(OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme);
        if (!validated.Succeeded)
        {
            // Not a token of this server (e.g. the retired API key sent as a bearer), expired or revoked. No details:
            // they would only help somebody probing.
            return validated.None ? AuthenticateResult.NoResult() : AuthenticateResult.Fail("Invalid access token.");
        }

        var token = validated.Principal;
        var userId = token.GetClaim(OpenIddictConstants.Claims.Subject);
        if (userId is null || !await adminLookup.IsActiveAdminAsync(userId, Context.RequestAborted))
        {
            McpLog.TokenOfInactiveAdmin(Logger);
            return AuthenticateResult.Fail("The admin of this token is not available.");
        }

        var identity = new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, userId),
                new Claim(ClaimTypes.Role, Roles.Admin),
                new Claim(AuthMethodClaim, AuthMethodValue),
            ],
            authenticationType: SchemeName);
        foreach (var scope in token.GetScopes())
            identity.AddClaim(new Claim(McpAccess.ScopeClaimType, scope));

        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName));
    }
}
