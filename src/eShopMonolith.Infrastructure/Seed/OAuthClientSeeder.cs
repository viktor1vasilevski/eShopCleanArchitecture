using eShopMonolith.Application.Constants;
using eShopMonolith.Infrastructure.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace eShopMonolith.Infrastructure.Seed;

/// <summary>
/// The two OAuth clients of the MCP endpoint and its two scopes (Phase 22). Idempotent: created the first time, brought
/// up to date on every run (e.g. when the public URL changes). These are the <b>only</b> clients: there is no
/// registration endpoint, so nobody can add a third.
/// <list type="bullet">
/// <item>public clients (no secret – nothing that could leak from Claude's settings), PKCE required;</item>
/// <item>explicit consent: the admin approves every new connection;</item>
/// <item>allowed: the authorization code and refresh token grants, the two scopes, <c>offline_access</c>, and this one
/// resource.</item>
/// </list>
/// </summary>
internal sealed partial class OAuthClientSeeder(
    IOpenIddictApplicationManager applications,
    IOpenIddictScopeManager scopes,
    IOptions<OAuthOptions> options,
    ILogger<OAuthClientSeeder> logger)
{
    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        if (options.Value.Resource is not { } resource)
        {
            LogSkipped();
            return;
        }

        await EnsureScopeAsync(McpAccess.ReadScope, "Read the shop's admin data", resource, cancellationToken);
        await EnsureScopeAsync(McpAccess.WriteScope, "Change the shop's admin data", resource, cancellationToken);

        await EnsureClientAsync(McpAccess.ClaudeAiClientId, "Claude (claude.ai, Desktop, mobile)", [McpAccess.ClaudeAiRedirectUri], resource, cancellationToken);
        await EnsureClientAsync(McpAccess.ClaudeCodeClientId, "Claude Code", McpAccess.ClaudeCodeRedirectUris, resource, cancellationToken);
    }

    private async Task EnsureScopeAsync(string name, string displayName, Uri resource, CancellationToken cancellationToken)
    {
        var descriptor = new OpenIddictScopeDescriptor { Name = name, DisplayName = displayName, Resources = { resource.AbsoluteUri } };
        if (await scopes.FindByNameAsync(name, cancellationToken) is { } existing)
            await scopes.UpdateAsync(existing, descriptor, cancellationToken);
        else
            await scopes.CreateAsync(descriptor, cancellationToken);
    }

    private async Task EnsureClientAsync(
        string clientId, string displayName, IEnumerable<string> redirectUris, Uri resource, CancellationToken cancellationToken)
    {
        var descriptor = new OpenIddictApplicationDescriptor
        {
            ClientId = clientId,
            ClientType = ClientTypes.Public,
            ConsentType = ConsentTypes.Explicit,
            DisplayName = displayName,
            Permissions =
            {
                Permissions.Endpoints.Authorization,
                Permissions.Endpoints.Token,
                Permissions.GrantTypes.AuthorizationCode,
                Permissions.GrantTypes.RefreshToken,
                Permissions.ResponseTypes.Code,
                Permissions.Prefixes.Scope + McpAccess.ReadScope,
                Permissions.Prefixes.Scope + McpAccess.WriteScope,
                Permissions.Prefixes.Scope + Scopes.OfflineAccess,
                Permissions.Prefixes.Resource + resource.AbsoluteUri,
            },
            Requirements = { Requirements.Features.ProofKeyForCodeExchange },
        };
        foreach (var uri in redirectUris)
            descriptor.RedirectUris.Add(new Uri(uri));

        if (await applications.FindByClientIdAsync(clientId, cancellationToken) is { } existing)
        {
            await applications.UpdateAsync(existing, descriptor, cancellationToken);
            return;
        }

        await applications.CreateAsync(descriptor, cancellationToken);
        LogClientCreated(clientId);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "OAuth clients not seeded: the MCP endpoint is switched off.")]
    private partial void LogSkipped();

    [LoggerMessage(Level = LogLevel.Information, Message = "Created the OAuth client {ClientId}.")]
    private partial void LogClientCreated(string clientId);
}
