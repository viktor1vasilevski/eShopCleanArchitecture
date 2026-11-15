using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Responses.Account;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Constants;
using Microsoft.AspNetCore.Identity;

namespace eShopMonolith.Infrastructure.Identity;

/// <summary>
/// The port to ASP.NET Core Identity for the account rules in Application (Phase 21). Each method does one Identity
/// thing and translates Identity's answer into the application's terms; no rule of the shop lives here.
/// <see cref="UserManager{TUser}"/> saves the shared <c>AppDbContext</c>, so a call inside
/// <c>IUnitOfWork.ExecuteInTransactionAsync</c> is part of that transaction.
/// </summary>
internal sealed class IdentityAccounts(
    UserManager<AppUser> userManager,
    SignInManager<AppUser> signInManager,
    OAuthGrants oauthGrants,
    TimeProvider timeProvider) : IIdentityAccounts
{
    // Identity's error codes we react to.
    private const string DuplicateEmailCode = nameof(IdentityErrorDescriber.DuplicateEmail);
    private const string DuplicateUserNameCode = nameof(IdentityErrorDescriber.DuplicateUserName);
    private const string InvalidTokenCode = nameof(IdentityErrorDescriber.InvalidToken);

    public async Task<AccountUser?> FindByIdAsync(string userId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ToAccountUser(await userManager.FindByIdAsync(userId));
    }

    public async Task<AccountUser?> FindByEmailAsync(string email, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ToAccountUser(await userManager.FindByEmailAsync(email));
    }

    public async Task<bool> IsAdminAsync(string userId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return await userManager.FindByIdAsync(userId) is { } user && await userManager.IsInRoleAsync(user, Roles.Admin);
    }

    public async Task<Result<string>> CreateCustomerUserAsync(string email, string password, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var user = new AppUser
        {
            UserName = email,
            Email = email,
            RegisteredAtUtc = timeProvider.GetUtcNow().UtcDateTime,
        };
        var created = await userManager.CreateAsync(user, password);
        if (!created.Succeeded)
        {
            // RequireUniqueEmail also catches the race of two registrations with the same address.
            return created.Errors.Any(e => e.Code is DuplicateEmailCode or DuplicateUserNameCode)
                ? Result.Failure<string>(AccountErrors.EmailTaken)
                : Result.Failure<string>(AccountErrors.RegistrationRejected(created.Errors.Select(e => e.Description)));
        }

        // Always the Customer role – there is no parameter for another one. Nothing a visitor sends can choose a role.
        var role = await userManager.AddToRoleAsync(user, Roles.Customer);
        if (!role.Succeeded)
            throw new InvalidOperationException(
                $"Adding a new user to the {Roles.Customer} role failed: {string.Join(" ", role.Errors.Select(e => e.Description))}");

        return Result.Success(user.Id);
    }

    public async Task<PasswordCheck> CheckPasswordAsync(string userId, string password, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var user = await RequireAsync(userId);

        var check = await signInManager.CheckPasswordSignInAsync(user, password, lockoutOnFailure: true);
        return check.IsLockedOut ? PasswordCheck.LockedOut
            : check.Succeeded ? PasswordCheck.Succeeded
            : PasswordCheck.Wrong;
    }

    public async Task DeleteUserAsync(string userId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var deleted = await userManager.DeleteAsync(await RequireAsync(userId));
        if (!deleted.Succeeded)
            throw new InvalidOperationException(string.Join(" ", deleted.Errors.Select(e => e.Description)));
    }

    public async Task<bool> ConfirmEmailAsync(string userId, string token, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return (await userManager.ConfirmEmailAsync(await RequireAsync(userId), token)).Succeeded;
    }

    public async Task MarkEmailConfirmedAsync(string userId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var user = await RequireAsync(userId);
        if (user.EmailConfirmed)
            return;

        user.EmailConfirmed = true;
        var updated = await userManager.UpdateAsync(user);
        if (!updated.Succeeded)
            throw new InvalidOperationException(string.Join(" ", updated.Errors.Select(e => e.Description)));
    }

    public async Task<Result> ResetPasswordAsync(string userId, string token, string newPassword, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var reset = await userManager.ResetPasswordAsync(await RequireAsync(userId), token, newPassword);
        if (reset.Succeeded)
        {
            // Every other session ends with the new security stamp; apps connected over OAuth too (Phase 22).
            await oauthGrants.RevokeAllAsync(userId, cancellationToken);
            return Result.Success();
        }

        return reset.Errors.Any(e => e.Code == InvalidTokenCode)
            ? Result.Failure(AccountErrors.InvalidToken)
            : Result.Failure(AccountErrors.PasswordRejected(reset.Errors.Select(e => e.Description)));
    }

    public async Task SignInAsync(string userId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await signInManager.SignInAsync(await RequireAsync(userId), isPersistent: false);
    }

    public Task SignOutAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return signInManager.SignOutAsync();
    }

    private AccountUser? ToAccountUser(AppUser? user) =>
        user is null ? null : new AccountUser(user.Id, user.Email ?? string.Empty, user.EmailConfirmed, AccountRules.IsBlocked(user, timeProvider));

    /// <summary>The caller found the user a moment ago; gone now means somebody deleted it meanwhile – unexpected.</summary>
    private async Task<AppUser> RequireAsync(string userId) =>
        await userManager.FindByIdAsync(userId) ?? throw new InvalidOperationException("The user does not exist (any more).");
}
