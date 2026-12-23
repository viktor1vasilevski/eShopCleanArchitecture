using System.Security.Claims;
using eShopMonolith.Application.Auditing;
using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Account;
using eShopMonolith.Application.Responses.Account;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Application.Validations;
using eShopMonolith.Application.Validations.Account;
using eShopMonolith.Infrastructure.Auditing;
using eShopMonolith.Infrastructure.Context;
using eShopMonolith.Infrastructure.Identity;
using FluentValidation;
using Microsoft.AspNetCore.Identity;

namespace eShopMonolith.Infrastructure.Services;

internal sealed class TwoFactorService(
    SignInManager<AppUser> signInManager,
    UserManager<AppUser> userManager,
    AppDbContext db,
    IUnitOfWork unitOfWork,
    OAuthGrants oauthGrants,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    IValidator<EnableTwoFactorRequest> enableValidator) : ITwoFactorService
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
            // Making the key writes a new security stamp: renew this session's cookie, or the set-up would sign it out.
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

        if (await enableValidator.CheckAsync(request, cancellationToken) is { } invalid)
            return Result.Failure<IReadOnlyList<string>>(invalid);

        // One transaction: two-factor sign-in without recovery codes could lock the admin out.
        AppUser? user = null;
        IReadOnlyList<string> codes = [];
        var enabled = await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            user = await userManager.FindByIdAsync(userId);
            if (user is null)
                return Result.Failure(AccountErrors.UserNotFound);

            var valid = await userManager.VerifyTwoFactorTokenAsync(
                user, userManager.Options.Tokens.AuthenticatorTokenProvider, TwoFactorCodeRules.Normalize(request.Code));
            if (!valid)
                return Result.Failure(AccountErrors.InvalidTwoFactorCode);

            // Saved with the switch (UserManager saves the whole context). The new stamp ends every session without 2FA.
            AddEvent(AuditAction.TwoFactorEnabled, user);
            var switched = (await userManager.SetTwoFactorEnabledAsync(user, true)).ToResult();
            if (switched.IsFailure)
                return switched;

            var made = await NewRecoveryCodesAsync(user);
            if (made.IsFailure)
                return made;

            codes = made.Value;
            return Result.Success();
        }, cancellationToken: cancellationToken);

        if (enabled.IsFailure)
            return Result.Failure<IReadOnlyList<string>>(enabled.Error);

        // This session just proved the second factor: from here on it counts as "mfa".
        await signInManager.SignInWithClaimsAsync(user!, isPersistent: false, [new Claim(AuthenticationMethods.ClaimType, AuthenticationMethods.MultiFactor)]);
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
        return await NewRecoveryCodesAsync(user);
    }

    public async Task<Result> ResetAuthenticatorAsync(string userId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        AppUser? user = null;
        var reset = await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            user = await userManager.FindByIdAsync(userId);
            if (user is null)
                return Result.Failure(AccountErrors.UserNotFound);

            AddEvent(AuditAction.TwoFactorReset, user);
            var switched = (await userManager.SetTwoFactorEnabledAsync(user, false)).ToResult();
            if (switched.IsFailure)
                return switched;

            var newKey = (await userManager.ResetAuthenticatorKeyAsync(user)).ToResult();
            if (newKey.IsFailure)
                return newKey;

            // A connection approved with the old second factor must not outlive it.
            await oauthGrants.RevokeAllAsync(user.Id, ct);
            return Result.Success();
        }, cancellationToken: cancellationToken);

        if (reset.IsFailure)
            return reset;

        // No working second factor any more: "password only" until the new key is set up.
        await signInManager.SignInWithClaimsAsync(user!, isPersistent: false, [new Claim(AuthenticationMethods.ClaimType, AuthenticationMethods.Password)]);
        return Result.Success();
    }

    public async Task<Result> ForgetRememberedDevicesAsync(string userId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        AppUser? user = null;
        var forgotten = await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            user = await userManager.FindByIdAsync(userId);
            if (user is null)
                return Result.Failure(AccountErrors.UserNotFound);

            // Identity keeps no list of remembered browsers: each cookie is bound to the security stamp, so a new stamp ends them.
            AddEvent(AuditAction.TwoFactorDevicesForgotten, user);
            var stamped = (await userManager.UpdateSecurityStampAsync(user)).ToResult();
            if (stamped.IsFailure)
                return stamped;

            // "Forget everything that was trusted": the apps connected over OAuth too.
            await oauthGrants.RevokeAllAsync(user.Id, ct);
            return Result.Success();
        }, cancellationToken: cancellationToken);

        if (forgotten.IsFailure)
            return forgotten;

        // This browser: drop its remember cookie, and renew the session's cookie so it survives the new stamp.
        await signInManager.ForgetTwoFactorClientAsync();
        await signInManager.RefreshSignInAsync(user!);
        return Result.Success();
    }

    /// <summary>
    /// Recovery codes: 10, single use; Identity keeps them in <c>AspNetUserTokens</c>. It answers <c>null</c> when it could
    /// not save them, without a reason; with no input to refuse, that is somebody else's change at the same time.
    /// </summary>
    private async Task<Result<IReadOnlyList<string>>> NewRecoveryCodesAsync(AppUser user) =>
        await userManager.GenerateNewTwoFactorRecoveryCodesAsync(user, TwoFactorKeys.RecoveryCodeCount) is { } codes
            ? Result.Success<IReadOnlyList<string>>([.. codes])
            : Result.Failure<IReadOnlyList<string>>(CommonErrors.ConcurrencyConflict);

    /// <summary>The entity is the Identity user (the admin has no <c>Customer</c> row); saved with the change.</summary>
    private void AddEvent(AuditAction action, AppUser user) =>
        db.Add(AuditEntry.Create(
            action, TwoFactorKeys.AuditEntityType, TwoFactorKeys.AuditEntityId(user), [], currentUser, timeProvider.GetUtcNow().UtcDateTime));
}
