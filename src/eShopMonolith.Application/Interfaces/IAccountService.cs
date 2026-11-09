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
}
