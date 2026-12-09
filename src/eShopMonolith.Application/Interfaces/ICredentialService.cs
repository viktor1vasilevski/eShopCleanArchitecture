using eShopMonolith.Application.Requests.Account;
using eShopMonolith.Application.Responses.Account;
using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Interfaces;

/// <summary>Signing in and out and changing the password: Identity and its cookies, no rule of the shop.</summary>
public interface ICredentialService
{
    /// <summary>
    /// Failed attempts count towards lockout. With 2FA on, the result says <c>RequiresTwoFactor</c> unless this browser
    /// remembers the second factor. An unknown address takes as long as a known one.
    /// </summary>
    Task<Result<LoginResponse>> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default);

    /// <summary>The second step of a sign-in. A wrong code (also a recovery code) counts towards lockout.</summary>
    Task<Result> SignInWithTwoFactorAsync(TwoFactorSignInRequest request, CancellationToken cancellationToken = default);

    Task LogoutAsync(CancellationToken cancellationToken = default);

    /// <summary>Re-issues the sign-in cookie, e.g. after the display name (a claim) changed.</summary>
    Task RefreshSignInAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>This session stays valid; every other session ends.</summary>
    Task<Result> ChangePasswordAsync(string userId, ChangePasswordRequest request, CancellationToken cancellationToken = default);
}
