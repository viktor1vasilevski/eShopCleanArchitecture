using eShopMonolith.Application.Responses.Account;
using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Interfaces;

/// <summary>
/// The port to ASP.NET Core Identity: each method does one Identity thing, <see cref="IAccountService"/> decides when.
/// Identity saves the shared unit of work, so inside <see cref="IUnitOfWork.ExecuteInTransactionAsync"/> it joins
/// that transaction.
/// </summary>
public interface IIdentityAccounts
{
    Task<AccountUser?> FindByIdAsync(string userId, CancellationToken cancellationToken = default);

    Task<AccountUser?> FindByEmailAsync(string email, CancellationToken cancellationToken = default);

    Task<bool> IsAdminAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>Always role <b>Customer</b>: no role parameter, so registration can never create an admin.</summary>
    Task<Result<string>> CreateCustomerUserAsync(string email, string password, CancellationToken cancellationToken = default);

    /// <summary>Without signing in. A wrong one counts towards the lockout.</summary>
    Task<PasswordCheck> CheckPasswordAsync(string userId, string password, CancellationToken cancellationToken = default);

    /// <summary>The database cascades to the shop's rows that belong to the user.</summary>
    Task DeleteUserAsync(string userId, CancellationToken cancellationToken = default);

    Task<bool> ConfirmEmailAsync(string userId, string token, CancellationToken cancellationToken = default);

    /// <summary>Without a token: the caller proved the mailbox another way.</summary>
    Task MarkEmailConfirmedAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>A new security stamp ends every other session.</summary>
    Task<Result> ResetPasswordAsync(string userId, string token, string newPassword, CancellationToken cancellationToken = default);

    /// <summary>A session cookie, not persistent.</summary>
    Task SignInAsync(string userId, CancellationToken cancellationToken = default);

    Task SignOutAsync(CancellationToken cancellationToken = default);
}
