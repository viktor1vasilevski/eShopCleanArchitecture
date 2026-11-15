using eShopMonolith.Application.Requests.Account;
using eShopMonolith.Application.Responses.Account;
using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Interfaces;

/// <summary>
/// Signing in and out, and the password of a signed-in user – ASP.NET Core Identity and its cookies, no rule of the shop
/// (Phase 21). Implemented in Infrastructure.
/// </summary>
public interface ICredentialService
{
    /// <summary>
    /// Signs the user in with a password. Failed attempts count towards lockout. With two-factor sign-in on, the result
    /// says <c>RequiresTwoFactor</c> and the user is not signed in until <see cref="SignInWithTwoFactorAsync"/> – unless
    /// this browser was told to remember the second factor (Phase 17): then the password signs in. An unknown address
    /// takes as long as a known one (Phase 20).
    /// </summary>
    Task<Result<LoginResponse>> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// The second step of a sign-in, for the user whose password was just checked (Identity remembers them in a short-lived
    /// cookie). A wrong code counts towards lockout, like a wrong password – also a wrong recovery code.
    /// </summary>
    Task<Result> SignInWithTwoFactorAsync(TwoFactorSignInRequest request, CancellationToken cancellationToken = default);

    /// <summary>Signs the current user out.</summary>
    Task LogoutAsync(CancellationToken cancellationToken = default);

    /// <summary>Re-issues the sign-in cookie, e.g. after the display name (a claim) changed.</summary>
    Task RefreshSignInAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Changes the password of the user with <paramref name="userId"/> and refreshes their sign-in,
    /// so the current session stays valid while other sessions are invalidated.
    /// </summary>
    Task<Result> ChangePasswordAsync(string userId, ChangePasswordRequest request, CancellationToken cancellationToken = default);
}
