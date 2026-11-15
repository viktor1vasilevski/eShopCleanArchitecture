using eShopMonolith.Application.Constants;
using eShopMonolith.Infrastructure.Options;
using Microsoft.AspNetCore.Authentication;
using ModelContextProtocol.AspNetCore.Authentication;
using ModelContextProtocol.Authentication;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace eShopMonolith.Web.Mcp.OAuth;

/// <summary>
/// OAuth 2.1 for the MCP endpoint (Phase 22). The shop is both sides:
/// <list type="bullet">
/// <item><b>Authorization server</b> (OpenIddict): authorization code + PKCE, a consent page for the signed-in admin
/// (with the second factor), access tokens for 15 minutes, rotating refresh tokens for 14 days. Discovery at
/// <c>/.well-known/oauth-authorization-server</c> (RFC 8414) and <c>/.well-known/openid-configuration</c>.</item>
/// <item><b>Resource server</b>: <c>/mcp</c> accepts a token only if it was issued here for exactly this resource
/// (RFC 8707: the audience). Without one, the MCP SDK's handler answers <c>401</c> with a pointer to the protected
/// resource metadata (RFC 9728), from which a client finds the authorization server on its own.</item>
/// </list>
/// Tokens use the ASP.NET Core Data Protection format: the same app issues and reads them, so no signing certificate is
/// needed. The clients are pre-registered (<c>OAuthClientSeeder</c>); there is no registration endpoint.
/// </summary>
public static class McpOAuthExtensions
{
    public const string AuthorizePath = "/connect/authorize";
    public const string TokenPath = "/connect/token";

    public static readonly TimeSpan AccessTokenLifetime = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan RefreshTokenLifetime = TimeSpan.FromDays(14);
    public static readonly TimeSpan RefreshTokenReuseLeeway = TimeSpan.FromSeconds(30);

    /// <summary>The URL of the MCP endpoint – the resource every token is for – from <c>Shop:PublicBaseUrl</c>.</summary>
    public static Uri ResourceFor(Uri publicBaseUrl) => new(publicBaseUrl, McpExtensions.Path.TrimStart('/'));

    /// <summary>The issuer: the shop's own address (its root).</summary>
    public static Uri IssuerFor(Uri publicBaseUrl) => new(publicBaseUrl.GetLeftPart(UriPartial.Authority) + "/");

    /// <summary>
    /// Adds the authorization server, the token validation and the <see cref="McpOAuthAuthenticationHandler"/> scheme.
    /// Called by <see cref="McpExtensions.AddShopMcp"/> only when MCP is switched on.
    /// </summary>
    public static AuthenticationBuilder AddMcpOAuth(
        this AuthenticationBuilder authentication, IServiceCollection services, Uri publicBaseUrl, bool isDevelopment)
    {
        var resource = ResourceFor(publicBaseUrl);
        var issuer = IssuerFor(publicBaseUrl);

        // The seeding registers the clients for exactly this resource.
        services.Configure<OAuthOptions>(o => o.Resource = resource);

        services.AddOpenIddict()
            .AddServer(server =>
            {
                server.SetIssuer(issuer);
                server.SetAuthorizationEndpointUris(AuthorizePath.TrimStart('/'))
                    .SetTokenEndpointUris(TokenPath.TrimStart('/'))
                    .SetConfigurationEndpointUris(".well-known/oauth-authorization-server", ".well-known/openid-configuration");

                // OAuth 2.1: only the authorization code (with PKCE, always) and refresh tokens.
                server.AllowAuthorizationCodeFlow()
                    .AllowRefreshTokenFlow()
                    .RequireProofKeyForCodeExchange();

                server.RegisterScopes(McpAccess.ReadScope, McpAccess.WriteScope, Scopes.OfflineAccess);
                // RFC 8707: a client may only ask for tokens for this resource.
                server.RegisterResources(resource.AbsoluteUri);

                // Short-lived access tokens; refresh tokens rotate on every use (OpenIddict's default "rolling" refresh
                // tokens), and a redeemed one used again revokes the whole chain – a stolen copy is noticed.
                server.SetAccessTokenLifetime(AccessTokenLifetime)
                    .SetRefreshTokenLifetime(RefreshTokenLifetime)
                    // A redeemed refresh token still works for this long: Claude waits 30 s for a refresh answer, and if
                    // the answer is lost on the way, its retry with the old token must not revoke the whole connection.
                    // Later, a reuse is treated as theft (the chain is revoked). OpenIddict's default, said explicitly.
                    .SetRefreshTokenReuseLeeway(RefreshTokenReuseLeeway);

                // Every token in the Data Protection format (read only by this app). OpenIddict still needs a signing and
                // an encryption key registered; ephemeral ones are enough, since no JWT is issued.
                server.UseDataProtection();
                server.AddEphemeralEncryptionKey()
                    .AddEphemeralSigningKey();

                var aspNetCore = server.UseAspNetCore()
                    // The authorize request is passed on to AuthorizationController (sign-in check, consent); the token
                    // endpoint is handled by OpenIddict itself.
                    .EnableAuthorizationEndpointPassthrough();
                if (isDevelopment)
                    aspNetCore.DisableTransportSecurityRequirement(); // http://localhost only
            })
            .AddValidation(validation =>
            {
                validation.UseLocalServer();
                validation.UseDataProtection();
                validation.UseAspNetCore();
                // A token for another resource is not accepted here.
                validation.AddAudiences(resource.AbsoluteUri);
                // Revoking ("Connected apps") works at once, not only when the access token expires.
                validation.EnableAuthorizationEntryValidation();
                validation.EnableTokenEntryValidation();
            });

        return authentication
            .AddScheme<AuthenticationSchemeOptions, McpOAuthAuthenticationHandler>(
                McpOAuthAuthenticationHandler.SchemeName,
                options => options.ForwardChallenge = McpAuthenticationDefaults.AuthenticationScheme)
            // The SDK's handler: the protected resource metadata document and the 401 that points to it.
            .AddMcp(options => options.ResourceMetadata = new ProtectedResourceMetadata
            {
                Resource = resource.AbsoluteUri,
                AuthorizationServers = { issuer.AbsoluteUri },
                ScopesSupported = [McpAccess.ReadScope, McpAccess.WriteScope],
                ResourceName = "eShopMonolith admin",
            });
    }
}
