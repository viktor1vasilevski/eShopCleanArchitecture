using eShopMonolith.Application.Requests.Account;
using eShopMonolith.Application.Responses.Account;
using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Interfaces;

/// <summary>
/// The admin's second factor: authenticator app, recovery codes, remembered devices. Every change records a security
/// event.
/// </summary>
public interface ITwoFactorService
{
    /// <summary>The key and QR link for the authenticator app (made the first time), and whether 2FA is on.</summary>
    Task<Result<TwoFactorSetupResponse>> GetSetupAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Needs a valid code; signs in again "with a second factor" and returns recovery codes – shown once, never stored
    /// readable.
    /// </summary>
    Task<Result<IReadOnlyList<string>>> EnableAsync(
        string userId, EnableTwoFactorRequest request, CancellationToken cancellationToken = default);

    /// <summary>New recovery codes; the old ones stop working.</summary>
    Task<Result<IReadOnlyList<string>>> RenewRecoveryCodesAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// For a new phone: 2FA is off until set up again, and this session counts as "password only", so the admin area
    /// sends the user to the set-up page.
    /// </summary>
    Task<Result> ResetAuthenticatorAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>A new security stamp: every browser asks for the code again, every other session ends.</summary>
    Task<Result> ForgetRememberedDevicesAsync(string userId, CancellationToken cancellationToken = default);
}
