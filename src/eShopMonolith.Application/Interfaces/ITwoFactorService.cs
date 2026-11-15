using eShopMonolith.Application.Requests.Account;
using eShopMonolith.Application.Responses.Account;
using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Interfaces;

/// <summary>
/// The admin's second factor (Phases 16 and 17): authenticator app, recovery codes, remembered devices – Identity and its
/// cookies, with a security event for every change (Phase 21: split out of the account service). Implemented in
/// Infrastructure.
/// </summary>
public interface ITwoFactorService
{
    /// <summary>The key and QR link for the authenticator app (made the first time), and whether 2FA is on.</summary>
    Task<Result<TwoFactorSetupResponse>> GetSetupAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Turns two-factor sign-in on if <paramref name="request"/> holds a valid code, signs the user in again as "signed in
    /// with a second factor", and returns new recovery codes – shown once, never stored readable by the app.
    /// </summary>
    Task<Result<IReadOnlyList<string>>> EnableAsync(
        string userId, EnableTwoFactorRequest request, CancellationToken cancellationToken = default);

    /// <summary>New recovery codes; the old ones stop working.</summary>
    Task<Result<IReadOnlyList<string>>> RenewRecoveryCodesAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// A new authenticator key (e.g. a new phone): two-factor sign-in is off until it is set up again, and this session
    /// counts as "password only" again, so the admin area sends the user to the set-up page.
    /// </summary>
    Task<Result> ResetAuthenticatorAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Ends "don't ask for a code on this device" for every browser (a new security stamp): the next sign-in asks for
    /// the code everywhere. Every other session ends too; this one stays signed in.
    /// </summary>
    Task<Result> ForgetRememberedDevicesAsync(string userId, CancellationToken cancellationToken = default);
}
