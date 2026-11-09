using eShopMonolith.Application.Requests.Account;
using eShopMonolith.Application.Responses.Account;
using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Interfaces;

/// <summary>
/// Sign-in for the current user. Implemented in Infrastructure, because it is a thin wrapper around
/// ASP.NET Core Identity.
/// </summary>
public interface IAccountService
{
    /// <summary>Signs the user in with a password. Failed attempts count towards lockout.</summary>
    Task<Result<LoginResponse>> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default);

    /// <summary>Signs the current user out.</summary>
    Task LogoutAsync(CancellationToken cancellationToken = default);
}
