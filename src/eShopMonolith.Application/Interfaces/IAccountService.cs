using eShopMonolith.Application.Requests.Account;
using eShopMonolith.Application.Responses.Account;
using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Interfaces;

/// <summary>
/// Sign-in and password operations for the current user. Implemented in Infrastructure, because it is a thin
/// wrapper around ASP.NET Core Identity.
/// </summary>
public interface IAccountService
{
    /// <summary>Signs the user in with a password. Failed attempts count towards lockout.</summary>
    Task<Result<LoginResponse>> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default);

    /// <summary>Signs the current user out.</summary>
    Task LogoutAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Changes the password of the user with <paramref name="userId"/> and refreshes their sign-in,
    /// so the current session stays valid while other sessions are invalidated.
    /// </summary>
    Task<Result> ChangePasswordAsync(string userId, ChangePasswordRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates the Identity user (role Customer – never an admin) and its <c>Customer</c> in <b>one transaction</b>,
    /// then signs the new customer in.
    /// </summary>
    Task<Result> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default);

    /// <summary>E-mail and display name of a customer. Fails for a user without a customer (the admin).</summary>
    Task<Result<ProfileResponse>> GetProfileAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>Re-issues the sign-in cookie, e.g. after the display name (a claim) changed.</summary>
    Task RefreshSignInAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// After checking the password, deletes the customer's account in one transaction: finished orders are anonymised,
    /// then the database cascades the delete to the customer, the basket and the reviews. Refused while an order is
    /// still open. Admins cannot be deleted this way.
    /// </summary>
    Task<Result> DeleteCustomerAsync(string userId, DeleteAccountRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Queues a new confirmation e-mail for the signed-in customer. Does nothing if the address is confirmed already or
    /// one was queued less than <c>AccountEmailMessage.MinInterval</c> ago.
    /// </summary>
    Task ResendConfirmationAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>Confirms the address with the token from the e-mail. Fails with <c>AccountErrors.InvalidToken</c>.</summary>
    Task<Result> ConfirmEmailAsync(ConfirmEmailRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Queues a reset e-mail – only for an existing, not blocked customer, and not again within
    /// <c>AccountEmailMessage.MinInterval</c>. Returns nothing on purpose: the caller must answer the same for every
    /// address, so nobody learns who has an account.
    /// </summary>
    Task RequestPasswordResetAsync(ForgotPasswordRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Sets a new password with the token from the e-mail. Every other session ends (new security stamp); the token
    /// works once. Also confirms the address (the link proved the mailbox). A lockout is <b>not</b> lifted.
    /// </summary>
    Task<Result> ResetPasswordAsync(ResetPasswordRequest request, CancellationToken cancellationToken = default);
}
