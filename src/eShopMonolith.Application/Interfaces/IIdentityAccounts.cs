using eShopMonolith.Application.Responses.Account;
using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Interfaces;

/// <summary>
/// The port to ASP.NET Core Identity for the account rules (<see cref="IAccountService"/>, Phase 21). Each method
/// <b>does</b> one Identity thing; the rules decide when. Implemented in Infrastructure over <c>UserManager</c> and
/// <c>SignInManager</c>, which save the shared unit of work – so inside <see cref="IUnitOfWork.ExecuteInTransactionAsync"/>
/// they are part of that transaction.
/// </summary>
public interface IIdentityAccounts
{
    Task<AccountUser?> FindByIdAsync(string userId, CancellationToken cancellationToken = default);

    Task<AccountUser?> FindByEmailAsync(string email, CancellationToken cancellationToken = default);

    Task<bool> IsAdminAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates a user in the role <b>Customer</b> and returns its id. There is no parameter for a role: registration can
    /// never create an admin. Fails with <c>AccountErrors.EmailTaken</c> or <c>AccountErrors.RegistrationRejected</c>.
    /// </summary>
    Task<Result<string>> CreateCustomerUserAsync(string email, string password, CancellationToken cancellationToken = default);

    /// <summary>Checks the password without signing in. A wrong one counts towards the lockout.</summary>
    Task<PasswordCheck> CheckPasswordAsync(string userId, string password, CancellationToken cancellationToken = default);

    /// <summary>Deletes the user; the database cascades to the shop's rows that belong to it.</summary>
    Task DeleteUserAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>Confirms the address with the token from the e-mail. <c>false</c> for a wrong or expired token.</summary>
    Task<bool> ConfirmEmailAsync(string userId, string token, CancellationToken cancellationToken = default);

    /// <summary>Marks the address as confirmed without a token (the caller proved the mailbox another way).</summary>
    Task MarkEmailConfirmedAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Sets a new password with the token from the e-mail; a new security stamp ends every other session. Fails with
    /// <c>AccountErrors.InvalidToken</c> or <c>AccountErrors.PasswordRejected</c>.
    /// </summary>
    Task<Result> ResetPasswordAsync(string userId, string token, string newPassword, CancellationToken cancellationToken = default);

    /// <summary>Signs the user in (a session cookie, not persistent).</summary>
    Task SignInAsync(string userId, CancellationToken cancellationToken = default);

    Task SignOutAsync(CancellationToken cancellationToken = default);
}
