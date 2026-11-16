using eShopMonolith.Application.Auditing;
using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Responses.Account;
using eShopMonolith.Application.Responses.Shared;
using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace eShopMonolith.Infrastructure.Identity;

/// <summary>
/// The admin's OAuth connections (Phase 22), over OpenIddict's authorization store. A connection is a <b>permanent
/// authorization</b>: every token Claude gets belongs to it, so revoking it ends them all (the validation checks the
/// authorization on every call). Each approval and revocation is a security event of the audit trail.
/// </summary>
internal sealed class McpConnections(
    IOpenIddictApplicationManager applications,
    IOpenIddictAuthorizationManager authorizations,
    IOpenIddictTokenManager tokens,
    ISecurityEvents securityEvents,
    IUnitOfWork unitOfWork) : IMcpConnections
{
    public async Task<string?> GetClientNameAsync(string clientId, CancellationToken cancellationToken = default) =>
        await applications.FindByClientIdAsync(clientId, cancellationToken) is { } application
            ? await applications.GetDisplayNameAsync(application, cancellationToken) ?? clientId
            : null;

    public async Task<string> ApproveAsync(
        string userId, string clientId, IReadOnlyCollection<string> scopes, CancellationToken cancellationToken = default)
    {
        var application = await applications.FindByClientIdAsync(clientId, cancellationToken)
            ?? throw new InvalidOperationException("The client was validated by OpenIddict a moment ago.");
        var applicationId = await applications.GetIdAsync(application, cancellationToken);

        // One connection per app (Phase 25). "Allow" again with the same rights – e.g. the app never redeemed the first
        // code – reuses the connection instead of adding a row. Other rights are a real reconnection: the new connection
        // replaces the old ones, whose tokens stop working.
        var replaced = new List<object>();
        await foreach (var existing in authorizations.FindAsync(
            userId, applicationId, Statuses.Valid, AuthorizationTypes.Permanent, scopes: null, cancellationToken))
        {
            var existingScopes = await authorizations.GetScopesAsync(existing, cancellationToken);
            if (existingScopes.ToHashSet(StringComparer.Ordinal).SetEquals(scopes))
            {
                return await authorizations.GetIdAsync(existing, cancellationToken)
                    ?? throw new InvalidOperationException("OpenIddict returned an authorization without an id.");
            }

            replaced.Add(existing);
        }

        foreach (var old in replaced)
        {
            await authorizations.TryRevokeAsync(old, cancellationToken);
            if (await authorizations.GetIdAsync(old, cancellationToken) is { } oldId)
                await tokens.RevokeByAuthorizationIdAsync(oldId, cancellationToken);
        }

        if (replaced.Count > 0)
            await RecordAsync(AuditAction.McpAppRevoked, userId, cancellationToken);

        var descriptor = new OpenIddictAuthorizationDescriptor
        {
            ApplicationId = applicationId,
            Subject = userId,
            Type = AuthorizationTypes.Permanent,
            Status = Statuses.Valid,
            CreationDate = DateTimeOffset.UtcNow,
        };
        descriptor.Scopes.UnionWith(scopes);
        var authorization = await authorizations.CreateAsync(descriptor, cancellationToken);

        await RecordAsync(AuditAction.McpAppConnected, userId, cancellationToken);
        return await authorizations.GetIdAsync(authorization, cancellationToken)
            ?? throw new InvalidOperationException("OpenIddict did not return the id of the new authorization.");
    }

    public async Task<IReadOnlyList<ConnectedAppResponse>> ListAsync(string userId, CancellationToken cancellationToken = default)
    {
        var connected = new List<ConnectedAppResponse>();
        await foreach (var authorization in authorizations.FindBySubjectAsync(userId, cancellationToken))
        {
            if (await authorizations.GetStatusAsync(authorization, cancellationToken) != Statuses.Valid
                || await authorizations.GetTypeAsync(authorization, cancellationToken) != AuthorizationTypes.Permanent)
            {
                continue;
            }

            var applicationId = await authorizations.GetApplicationIdAsync(authorization, cancellationToken);
            var application = applicationId is null ? null : await applications.FindByIdAsync(applicationId, cancellationToken);
            var name = application is null ? "(unknown app)" : await applications.GetDisplayNameAsync(application, cancellationToken) ?? "(unnamed app)";

            connected.Add(new ConnectedAppResponse(
                (await authorizations.GetIdAsync(authorization, cancellationToken))!,
                name,
                [.. (await authorizations.GetScopesAsync(authorization, cancellationToken)).Where(s => s != Scopes.OfflineAccess)],
                (await authorizations.GetCreationDateAsync(authorization, cancellationToken))?.UtcDateTime));
        }

        return [.. connected.OrderByDescending(c => c.ConnectedAtUtc)];
    }

    public async Task<Result> RevokeAsync(string userId, string connectionId, CancellationToken cancellationToken = default)
    {
        var authorization = await authorizations.FindByIdAsync(connectionId, cancellationToken);
        // Someone else's connection is "not found", exactly like one that does not exist.
        if (authorization is null || await authorizations.GetSubjectAsync(authorization, cancellationToken) != userId)
            return Result.Failure(AccountErrors.ConnectionNotFound);

        await authorizations.TryRevokeAsync(authorization, cancellationToken);
        await tokens.RevokeByAuthorizationIdAsync(connectionId, cancellationToken);
        await RecordAsync(AuditAction.McpAppRevoked, userId, cancellationToken);
        return Result.Success();
    }

    /// <summary>A security event about the user's own account – the entity is the Identity user, as for the 2FA events.</summary>
    private async Task RecordAsync(AuditAction action, string userId, CancellationToken cancellationToken)
    {
        securityEvents.Record(action, TwoFactorKeys.AuditEntityType, Guid.TryParse(userId, out var id) ? id : Guid.Empty);
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }
}
