using System.Security.Claims;
using eShopMonolith.Application.Auditing;
using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Account;
using eShopMonolith.Application.Responses.Account;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Application.Validations.Account;
using eShopMonolith.Infrastructure.Auditing;
using eShopMonolith.Infrastructure.Context;
using eShopMonolith.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;

namespace eShopMonolith.Infrastructure.Services;

/// <summary>
/// The admin's second factor (Phases 16 and 17) – Identity's authenticator key, recovery codes and remember cookie, with
/// a security event for every change (Phase 21: split out of the former account service).
/// </summary>
internal sealed class TwoFactorService(
    SignInManager<AppUser> signInManager,
    UserManager<AppUser> userManager,
    AppDbContext db,
    OAuthGrants oauthGrants,
    ICurrentUser currentUser,
    TimeProvider timeProvider) : ITwoFactorService
{
    public async Task<Result<TwoFactorSetupResponse>> GetSetupAsync(string userId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var user = await userManager.FindByIdAsync(userId);
        if (user?.Email is null)
            return Result.Failure<TwoFactorSetupResponse>(AccountErrors.UserNotFound);

        var key = await userManager.GetAuthenticatorKeyAsync(user);
        if (string.IsNullOrEmpty(key))
        {
            // The first visit makes the key. That also writes a new security stamp; renew this session's cookie, so the
            // stamp check does not sign the user out in the middle of the set-up.
            await userManager.ResetAuthenticatorKeyAsync(user);
            key = await userManager.GetAuthenticatorKeyAsync(user)
                ?? throw new InvalidOperationException("Identity did not store the new authenticator key.");
            await signInManager.RefreshSignInAsync(user);
        }

        return Result.Success(new TwoFactorSetupResponse(
            await userManager.GetTwoFactorEnabledAsync(user),
            TwoFactorKeys.FormatForTyping(key),
            TwoFactorKeys.AuthenticatorUri(user.Email, key),
            await userManager.CountRecoveryCodesAsync(user)));
    }

    public async Task<Result<IReadOnlyList<string>>> EnableAsync(
        string userId, EnableTwoFactorRequest request, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var user = await userManager.FindByIdAsync(userId);
        if (user is null)
            return Result.Failure<IReadOnlyList<string>>(AccountErrors.UserNotFound);

        var valid = await userManager.VerifyTwoFactorTokenAsync(
            user, userManager.Options.Tokens.AuthenticatorTokenProvider, TwoFactorCodeRules.Normalize(request.Code));
        if (!valid)
            return Result.Failure<IReadOnlyList<string>>(AccountErrors.InvalidTwoFactorCode);

        // Saved by the same SaveChanges as the switch (UserManager saves the whole context). A new security stamp ends
        // every other session of this user – they were signed in without the second factor.
        AddEvent(AuditAction.TwoFactorEnabled, user);
        await userManager.SetTwoFactorEnabledAsync(user, true);
        var codes = await NewRecoveryCodesAsync(user);

        // This session proved the second factor just now: from here on it counts as "mfa" (the admin area needs it).
        await signInManager.SignInWithClaimsAsync(user, isPersistent: false, [new Claim(AuthenticationMethods.ClaimType, AuthenticationMethods.MultiFactor)]);
        return Result.Success(codes);
    }

    public async Task<Result<IReadOnlyList<string>>> RenewRecoveryCodesAsync(string userId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var user = await userManager.FindByIdAsync(userId);
        if (user is null)
            return Result.Failure<IReadOnlyList<string>>(AccountErrors.UserNotFound);
        if (!await userManager.GetTwoFactorEnabledAsync(user))
            return Result.Failure<IReadOnlyList<string>>(AccountErrors.TwoFactorNotEnabled);

        AddEvent(AuditAction.RecoveryCodesRenewed, user);
        return Result.Success(await NewRecoveryCodesAsync(user));
    }

    public async Task<Result> ResetAuthenticatorAsync(string userId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var user = await userManager.FindByIdAsync(userId);
        if (user is null)
            return Result.Failure(AccountErrors.UserNotFound);

        AddEvent(AuditAction.TwoFactorReset, user);
        await userManager.SetTwoFactorEnabledAsync(user, false);
        await userManager.ResetAuthenticatorKeyAsync(user);
        // A connection approved with the old second factor must not outlive it (Phase 22).
        await oauthGrants.RevokeAllAsync(user.Id, cancellationToken);

        // The old key is gone, so this session no longer has a working second factor: "password only" until the new
        // key is set up – the admin area sends the user to the set-up page.
        await signInManager.SignInWithClaimsAsync(user, isPersistent: false, [new Claim(AuthenticationMethods.ClaimType, AuthenticationMethods.Password)]);
        return Result.Success();
    }

    public async Task<Result> ForgetRememberedDevicesAsync(string userId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var user = await userManager.FindByIdAsync(userId);
        if (user is null)
            return Result.Failure(AccountErrors.UserNotFound);

        // Identity keeps no list of remembered browsers – each holds a cookie bound to the security stamp. A new stamp
        // makes all of them worthless (and ends every other session); the event is saved by the same SaveChanges.
        AddEvent(AuditAction.TwoFactorDevicesForgotten, user);
        await userManager.UpdateSecurityStampAsync(user);

        // This browser: drop its remember cookie, and renew the session's cookie so it survives the new stamp.
        await signInManager.ForgetTwoFactorClientAsync();
        await signInManager.RefreshSignInAsync(user);
        // "Forget everything that was trusted": the apps connected over OAuth too (Phase 22).
        await oauthGrants.RevokeAllAsync(user.Id, cancellationToken);
        return Result.Success();
    }

    /// <summary>Recovery codes: 10, single use; Identity keeps them in <c>AspNetUserTokens</c>.</summary>
    private async Task<IReadOnlyList<string>> NewRecoveryCodesAsync(AppUser user) =>
        [.. await userManager.GenerateNewTwoFactorRecoveryCodesAsync(user, TwoFactorKeys.RecoveryCodeCount) ?? []];

    /// <summary>
    /// A security event about the user's own account (the admin has no <c>Customer</c> row, so the entity is the Identity
    /// user). Added to the context: the next UserManager save writes it together with the change.
    /// </summary>
    private void AddEvent(AuditAction action, AppUser user) =>
        db.Add(AuditEntry.Create(
            action, TwoFactorKeys.AuditEntityType, TwoFactorKeys.AuditEntityId(user), [], currentUser, timeProvider.GetUtcNow().UtcDateTime));
}
