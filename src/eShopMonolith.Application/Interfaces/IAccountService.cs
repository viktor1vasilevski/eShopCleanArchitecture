using eShopMonolith.Application.Requests.Account;
using eShopMonolith.Application.Responses.Account;
using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Interfaces;

/// <summary>
/// The shop's rules about a customer's account. Signing in is <see cref="ICredentialService"/>, the admin's second
/// factor <see cref="ITwoFactorService"/>.
/// </summary>
public interface IAccountService
{
    /// <summary>User (never an admin), customer and confirmation e-mail in <b>one transaction</b>; then signs in.</summary>
    Task<Result> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default);

    /// <summary>Fails for a user without a customer (the admin).</summary>
    Task<Result<ProfileResponse>> GetProfileAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks the password, anonymises the finished orders and deletes the account in one transaction. Refused while
    /// an order is open, and for the admin.
    /// </summary>
    Task<Result> DeleteCustomerAsync(string userId, DeleteAccountRequest request, CancellationToken cancellationToken = default);

    /// <summary>Nothing if already confirmed or one was queued less than <c>AccountEmailMessage.MinInterval</c> ago.</summary>
    Task ResendConfirmationAsync(string userId, CancellationToken cancellationToken = default);

    Task<Result> ConfirmEmailAsync(ConfirmEmailRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Only for an existing, not blocked customer, at most once per <c>AccountEmailMessage.MinInterval</c>. Fails only
    /// for a malformed address: otherwise the answer is the same for every address (no user enumeration).
    /// </summary>
    Task<Result> RequestPasswordResetAsync(ForgotPasswordRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Ends every other session; the token works once. Also confirms the address (the link proved the mailbox).
    /// A lockout is <b>not</b> lifted.
    /// </summary>
    Task<Result> ResetPasswordAsync(ResetPasswordRequest request, CancellationToken cancellationToken = default);
}
