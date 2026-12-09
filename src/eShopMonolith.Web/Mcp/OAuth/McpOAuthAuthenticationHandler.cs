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
/// OpenIddict checks the token; this handler asks whether the user is <b>still</b> an admin with 2FA and builds the
/// principal (admin role, <c>auth_method = mcp</c>, one claim per scope). The challenge goes to the MCP SDK's handler,
/// whose 401 points the client to the authorization server.
/// </summary>
public sealed class McpOAuthAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> schemeOptions,
    ILoggerFactory loggerFactory,
    UrlEncoder encoder,
    IAdminLookup adminLookup)
    : AuthenticationHandler<AuthenticationSchemeOptions>(schemeOptions, loggerFactory, encoder)
{
    public const string SchemeName = "McpOAuth";

    /// <summary>Tells "admin through MCP" from "admin in the browser", for the audit trail.</summary>
    public const string AuthMethodClaim = "auth_method";
    public const string AuthMethodValue = "mcp";

    private const string BearerPrefix = "Bearer ";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        string? authorization = Request.Headers[HeaderNames.Authorization];
        if (authorization?.StartsWith(BearerPrefix, StringComparison.OrdinalIgnoreCase) != true)
            return AuthenticateResult.NoResult();

        var validated = await Context.AuthenticateAsync(OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme);
        if (!validated.Succeeded)
        {
            // No details: they would only help somebody probing.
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
