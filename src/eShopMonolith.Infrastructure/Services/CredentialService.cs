using System.Security.Claims;
using eShopMonolith.Application.Auditing;
using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Account;
using eShopMonolith.Application.Responses.Account;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Application.Validations.Account;
using eShopMonolith.Domain.Constants;
using eShopMonolith.Infrastructure.Auditing;
using eShopMonolith.Infrastructure.Context;
using eShopMonolith.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;

namespace eShopMonolith.Infrastructure.Services;

/// <summary>
/// Signing in and out and changing the password – ASP.NET Core Identity's <see cref="SignInManager{TUser}"/> and its
/// cookies, no rule of the shop (Phase 21: split out of the former account service; the rules are in Application).
/// </summary>
internal sealed class CredentialService(
    SignInManager<AppUser> signInManager,
    UserManager<AppUser> userManager,
    AppDbContext db,
    OAuthGrants oauthGrants,
    ICurrentUser currentUser,
    TimeProvider timeProvider) : ICredentialService
{
    // Identity's error code we react to.
    private const string PasswordMismatchCode = nameof(IdentityErrorDescriber.PasswordMismatch);

    /// <summary>
    /// A hash of a random password nobody knows, made once per process with Identity's default hasher – the one the app
    /// uses, so checking against it costs the same as checking a real user's password.
    /// </summary>
    private static readonly Lazy<string> DummyPasswordHash = new(() =>
        new PasswordHasher<AppUser>().HashPassword(new AppUser(), Guid.NewGuid().ToString("N")));

    public async Task<Result<LoginResponse>> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var user = await userManager.FindByEmailAsync(request.Email);
        if (user is null)
        {
            // The same work as for a known address – one password hash check – so the response time does not tell
            // whether the address is registered (Phase 20). The forgot-password page answers the same for both already.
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
        // The password was right; Identity now remembers the user in a short-lived cookie until the code is entered.
        if (result.RequiresTwoFactor)
            return Result.Success(new LoginResponse(user.Email!, isAdmin, RequiresTwoFactor: true));
        if (!result.Succeeded)
            return Result.Failure<LoginResponse>(AccountErrors.InvalidCredentials);

        // Two-factor sign-in is on, yet the password was enough: this browser was told to remember the second factor
        // (Phase 17). Identity signed the session in as "pwd"; say what it really is, so the admin area lets it in.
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

        // Who passed the password step (the two-factor cookie lives a few minutes): nobody → start again.
        var user = await signInManager.GetTwoFactorAuthenticationUserAsync();
        if (user is null)
            return Result.Failure(AccountErrors.TwoFactorSignInExpired);

        SignInResult result;
        if (request.IsRecoveryCode)
        {
            result = await signInManager.TwoFactorRecoveryCodeSignInAsync(TwoFactorCodeRules.NormalizeRecoveryCode(request.Code));
            // Identity does not count wrong recovery codes ("they are random"); here they count like every other wrong
            // secret, so the lockout also limits guessing them.
            if (!result.Succeeded && !result.IsLockedOut)
                await userManager.AccessFailedAsync(user);
        }
        else
        {
            // "Don't ask for a code on this device" (Phase 17): Identity adds a second cookie that lets this browser skip
            // the code step until it expires or the user's security stamp changes.
            result = await signInManager.TwoFactorAuthenticatorSignInAsync(
                TwoFactorCodeRules.Normalize(request.Code), request.RememberMe, rememberClient: request.RememberDevice);

            if (result.Succeeded && request.RememberDevice)
            {
                // The request started signed out, so the actor is named explicitly: the code proved who it is.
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

        var user = await userManager.FindByIdAsync(userId);
        if (user is null)
            return Result.Failure(AccountErrors.UserNotFound);

        var result = await userManager.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);
        if (!result.Succeeded)
        {
            return result.Errors.Any(e => e.Code == PasswordMismatchCode)
                ? Result.Failure(AccountErrors.IncorrectCurrentPassword)
                : Result.Failure(AccountErrors.PasswordRejected(result.Errors.Select(e => e.Description)));
        }

        // ChangePasswordAsync rotates the security stamp, which invalidates every existing cookie.
        // Re-issue the cookie for this session so the user is not logged out of the current browser.
        await signInManager.RefreshSignInAsync(user);
        // Apps connected over OAuth (Claude, Phase 22) end with the other sessions.
        await oauthGrants.RevokeAllAsync(user.Id, cancellationToken);
        return Result.Success();
    }
}
