using OpenIddict.Abstractions;

namespace eShopMonolith.Infrastructure.Identity;

/// <summary>
/// Ends every OAuth connection of a user at once (Phase 22): their authorizations ("Connected apps") and every token
/// issued under them. Called where the user's other sessions end too – a password change, "Forget remembered devices",
/// resetting the authenticator: a connection approved before must not outlive them.
/// </summary>
internal sealed class OAuthGrants(IOpenIddictAuthorizationManager authorizations, IOpenIddictTokenManager tokens)
{
    public async Task RevokeAllAsync(string userId, CancellationToken cancellationToken = default)
    {
        await authorizations.RevokeBySubjectAsync(userId, cancellationToken);
        await tokens.RevokeBySubjectAsync(userId, cancellationToken);
    }
}
