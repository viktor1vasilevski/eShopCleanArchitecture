using eShopMonolith.Application.Constants;
using eShopMonolith.Infrastructure.Options;
using Microsoft.AspNetCore.Authentication;
using ModelContextProtocol.AspNetCore.Authentication;
using ModelContextProtocol.Authentication;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace eShopMonolith.Web.Mcp.OAuth;

/// <summary>
/// OAuth 2.1 for the MCP endpoint; the shop is both the authorization server (OpenIddict) and the resource server.
/// Data Protection tokens: the same app issues and reads them, so no signing certificate. See <c>docs/mcp-server.md</c>.
/// </summary>
public static class McpOAuthExtensions
{
    public const string AuthorizePath = "/connect/authorize";
    public const string TokenPath = "/connect/token";

    public static readonly TimeSpan AccessTokenLifetime = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan RefreshTokenLifetime = TimeSpan.FromDays(14);
    public static readonly TimeSpan RefreshTokenReuseLeeway = TimeSpan.FromSeconds(30);

    /// <summary>The resource every token is for.</summary>
    public static Uri ResourceFor(Uri publicBaseUrl) => new(publicBaseUrl, McpExtensions.Path.TrimStart('/'));

    public static Uri IssuerFor(Uri publicBaseUrl) => new(publicBaseUrl.GetLeftPart(UriPartial.Authority) + "/");

    /// <summary>Only when MCP is switched on.</summary>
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

                // Refresh tokens rotate; a redeemed one used again revokes the chain, so a stolen copy is noticed.
                server.SetAccessTokenLifetime(AccessTokenLifetime)
                    .SetRefreshTokenLifetime(RefreshTokenLifetime)
                    // If a refresh answer is lost, Claude's retry with the old token must not revoke the connection.
                    .SetRefreshTokenReuseLeeway(RefreshTokenReuseLeeway);

                // OpenIddict still needs signing and encryption keys; ephemeral ones do, since no JWT is issued.
                server.UseDataProtection();
                server.AddEphemeralEncryptionKey()
                    .AddEphemeralSigningKey();

                var aspNetCore = server.UseAspNetCore()
                    // To AuthorizationController (sign-in, consent); OpenIddict handles the token endpoint itself.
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
