using System.Security.Claims;
using eShopMonolith.Application.Auditing;
using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Account;
using eShopMonolith.Application.Responses.Account;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Application.Validations;
using eShopMonolith.Application.Validations.Account;
using eShopMonolith.Domain.Constants;
using eShopMonolith.Infrastructure.Auditing;
using eShopMonolith.Infrastructure.Context;
using eShopMonolith.Infrastructure.Identity;
using FluentValidation;
using Microsoft.AspNetCore.Identity;

namespace eShopMonolith.Infrastructure.Services;

internal sealed class CredentialService(
    SignInManager<AppUser> signInManager,
    UserManager<AppUser> userManager,
    AppDbContext db,
    IUnitOfWork unitOfWork,
    OAuthGrants oauthGrants,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    IValidator<LoginRequest> loginValidator,
    IValidator<TwoFactorSignInRequest> twoFactorValidator,
    IValidator<ChangePasswordRequest> changePasswordValidator) : ICredentialService
{
    private const string PasswordMismatchCode = nameof(IdentityErrorDescriber.PasswordMismatch);

    /// <summary>A random password's hash: checking against it costs the same as checking a real user's password.</summary>
    private static readonly Lazy<string> DummyPasswordHash = new(() =>
        new PasswordHasher<AppUser>().HashPassword(new AppUser(), Guid.NewGuid().ToString("N")));

    public async Task<Result<LoginResponse>> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (await loginValidator.CheckAsync(request, cancellationToken) is { } invalid)
            return Result.Failure<LoginResponse>(invalid);

        var user = await userManager.FindByEmailAsync(request.Email);
        if (user is null)
        {
            // The same work as for a known address, so the response time does not tell whether it is registered.
            userManager.PasswordHasher.VerifyHashedPassword(new AppUser(), DummyPasswordHash.Value, request.Password);
            return Result.Failure<LoginResponse>(AccountErrors.InvalidCredentials);
        }

        var result = await signInManager.PasswordSignInAsync(
            user, request.Password, request.RememberMe, lockoutOnFailure: true);

        if (result.IsLockedOut)
            return Result.Failure<LoginResponse>(AccountErrors.LockedOut);
        if (result.IsNotAllowed)
            return Result.Failure<LoginResponse>(AccountErrors.NotAllowed);

        var isAdmin = await userManager.IsInRoleAsync(user, Roles.Admin);
        if (result.RequiresTwoFactor)
            return Result.Success(new LoginResponse(user.Email!, isAdmin, RequiresTwoFactor: true));
        if (!result.Succeeded)
            return Result.Failure<LoginResponse>(AccountErrors.InvalidCredentials);

        // 2FA is on, yet the password was enough: a remembered browser. Identity wrote "pwd"; say what it really is.
        if (await userManager.GetTwoFactorEnabledAsync(user) && await signInManager.IsTwoFactorClientRememberedAsync(user))
        {
            await signInManager.SignInWithClaimsAsync(
                user, request.RememberMe, [new Claim(AuthenticationMethods.ClaimType, AuthenticationMethods.RememberedDevice)]);
        }

        return Result.Success(new LoginResponse(user.Email!, isAdmin));
    }

    public async Task<Result> SignInWithTwoFactorAsync(TwoFactorSignInRequest request, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (await twoFactorValidator.CheckAsync(request, cancellationToken) is { } invalid)
            return Result.Failure(invalid);

        // Nobody (the two-factor cookie lives a few minutes): start again.
        var user = await signInManager.GetTwoFactorAuthenticationUserAsync();
        if (user is null)
            return Result.Failure(AccountErrors.TwoFactorSignInExpired);

        SignInResult result;
        if (request.IsRecoveryCode)
        {
            // Identity checks the lockout before an authenticator code, but not before a recovery code.
            if (await userManager.IsLockedOutAsync(user))
                return Result.Failure(AccountErrors.LockedOut);

            result = await signInManager.TwoFactorRecoveryCodeSignInAsync(TwoFactorCodeRules.NormalizeRecoveryCode(request.Code));
            // Identity does not count wrong recovery codes; here they count, so the lockout limits guessing them too.
            if (!result.Succeeded && !result.IsLockedOut)
                await userManager.AccessFailedAsync(user);
        }
        else
        {
            // "Don't ask on this device": a cookie valid until it expires or the security stamp changes.
            result = await signInManager.TwoFactorAuthenticatorSignInAsync(
                TwoFactorCodeRules.Normalize(request.Code), request.RememberMe, rememberClient: request.RememberDevice);

            if (result.Succeeded && request.RememberDevice)
            {
                // Signed out until now: the code proved who it is.
                var actorKind = await userManager.IsInRoleAsync(user, Roles.Admin) ? AuditActorKind.Admin : AuditActorKind.Customer;
                db.Add(AuditEntry.Create(
                    AuditAction.TwoFactorDeviceRemembered, TwoFactorKeys.AuditEntityType, TwoFactorKeys.AuditEntityId(user), [],
                    user.Id, actorKind, currentUser.Channel, timeProvider.GetUtcNow().UtcDateTime));
                await db.SaveChangesAsync(cancellationToken);
            }
        }

        if (result.Succeeded)
            return Result.Success();

        return result.IsLockedOut || await userManager.IsLockedOutAsync(user)
            ? Result.Failure(AccountErrors.LockedOut)
            : Result.Failure(AccountErrors.InvalidTwoFactorCode);
    }

    public Task LogoutAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return signInManager.SignOutAsync();
    }

    public async Task RefreshSignInAsync(string userId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (await userManager.FindByIdAsync(userId) is { } user)
            await signInManager.RefreshSignInAsync(user);
    }

    public async Task<Result> ChangePasswordAsync(string userId, ChangePasswordRequest request, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (await changePasswordValidator.CheckAsync(request, cancellationToken) is { } invalid)
            return Result.Failure(invalid);

        // One transaction: a new password that leaves the connected apps their access would look done, and is not.
        AppUser? user = null;
        var changed = await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            user = await userManager.FindByIdAsync(userId);
            if (user is null)
                return Result.Failure(AccountErrors.UserNotFound);

            var result = await userManager.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);
            if (!result.Succeeded)
            {
                return result.Errors.Any(e => e.Code == PasswordMismatchCode)
                    ? Result.Failure(AccountErrors.IncorrectCurrentPassword)
                    : Result.Failure(AccountErrors.PasswordRejected(result.Errors.Select(e => e.Description)));
            }

            // Apps connected over OAuth end with the other sessions.
            await oauthGrants.RevokeAllAsync(user.Id, ct);
            return Result.Success();
        }, isCommitted: _ => HasPasswordAsync(userId, request.NewPassword), cancellationToken: cancellationToken);

        if (changed.IsFailure)
            return changed;

        // The new security stamp ended every session: re-issue this one's cookie. Last, because a cookie cannot be rolled back.
        await signInManager.RefreshSignInAsync(user!);
        return Result.Success();
    }

    private async Task<bool> HasPasswordAsync(string userId, string password) =>
        await userManager.FindByIdAsync(userId) is { } user && await userManager.CheckPasswordAsync(user, password);
}
