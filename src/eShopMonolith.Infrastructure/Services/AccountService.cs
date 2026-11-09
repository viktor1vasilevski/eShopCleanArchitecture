using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Account;
using eShopMonolith.Application.Responses.Account;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Constants;
using eShopMonolith.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;

namespace eShopMonolith.Infrastructure.Services;

/// <summary>
/// Lives in Infrastructure (not Application) because it is a thin wrapper around
/// ASP.NET Core Identity's <see cref="SignInManager{TUser}"/> and <see cref="UserManager{TUser}"/>.
/// </summary>
internal sealed class AccountService(
    SignInManager<AppUser> signInManager,
    UserManager<AppUser> userManager) : IAccountService
{
    public async Task<Result<LoginResponse>> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var user = await userManager.FindByEmailAsync(request.Email);
        if (user is null)
            return Result.Failure<LoginResponse>(AccountErrors.InvalidCredentials);

        var result = await signInManager.PasswordSignInAsync(
            user, request.Password, request.RememberMe, lockoutOnFailure: true);

        if (result.IsLockedOut)
            return Result.Failure<LoginResponse>(AccountErrors.LockedOut);
        if (result.IsNotAllowed)
            return Result.Failure<LoginResponse>(AccountErrors.NotAllowed);
        if (!result.Succeeded)
            return Result.Failure<LoginResponse>(AccountErrors.InvalidCredentials);

        var isAdmin = await userManager.IsInRoleAsync(user, Roles.Admin);
        return Result.Success(new LoginResponse(user.Email!, isAdmin));
    }

    public Task LogoutAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return signInManager.SignOutAsync();
    }
}
