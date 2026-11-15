using eShopMonolith.Application.Requests.Account;
using eShopMonolith.Application.Responses.Account;
using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Interfaces;

/// <summary>
/// A customer's account – the shop's rules about it: registration, profile, deletion, the confirmation and reset e-mails
/// (Phase 21: moved to Application). Identity is reached through <see cref="IIdentityAccounts"/>; signing in is
/// <see cref="ICredentialService"/>, the admin's second factor <see cref="ITwoFactorService"/>.
/// </summary>
public interface IAccountService
{
    /// <summary>
    /// Creates the Identity user (role Customer – never an admin), its <c>Customer</c> and the confirmation e-mail in
    /// <b>one transaction</b>, then signs the new customer in.
    /// </summary>
    Task<Result> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default);

    /// <summary>E-mail and display name of a customer. Fails for a user without a customer (the admin).</summary>
    Task<Result<ProfileResponse>> GetProfileAsync(string userId, CancellationToken cancellationToken = default);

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
