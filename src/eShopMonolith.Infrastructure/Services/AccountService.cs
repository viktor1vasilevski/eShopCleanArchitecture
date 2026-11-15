using System.Data;
using System.Security.Claims;
using eShopMonolith.Application.Auditing;
using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Helpers;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Messaging;
using eShopMonolith.Application.Requests.Account;
using eShopMonolith.Application.Responses.Account;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Application.Validations.Account;
using eShopMonolith.Domain.Constants;
using eShopMonolith.Domain.Entities;
using eShopMonolith.Infrastructure.Auditing;
using eShopMonolith.Infrastructure.Context;
using eShopMonolith.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace eShopMonolith.Infrastructure.Services;

/// <summary>
/// Lives in Infrastructure (not Application) because it is a thin wrapper around
/// ASP.NET Core Identity's <see cref="SignInManager{TUser}"/> and <see cref="UserManager{TUser}"/>.
/// Identity uses the same <see cref="AppDbContext"/> as the shop, so registration can save the user and the
/// customer in one transaction.
/// </summary>
internal sealed class AccountService(
    SignInManager<AppUser> signInManager,
    UserManager<AppUser> userManager,
    AppDbContext db,
    ICurrentUser currentUser,
    TimeProvider timeProvider) : IAccountService
{
    // Identity's error codes we react to.
    private const string PasswordMismatchCode = nameof(IdentityErrorDescriber.PasswordMismatch);
    private const string DuplicateEmailCode = nameof(IdentityErrorDescriber.DuplicateEmail);
    private const string DuplicateUserNameCode = nameof(IdentityErrorDescriber.DuplicateUserName);
    private const string InvalidTokenCode = nameof(IdentityErrorDescriber.InvalidToken);

    public async Task<Result<LoginResponse>> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var user = await userManager.FindByEmailAsync(request.Email);
        if (user is null)
        {
            // The same work as for a known address – one password hash check – so the response time does not tell
            // whether the address is registered (Phase 20). The forgot-password page answers the same for both already.
            VerifyAgainstDummyHash(request.Password);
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

    /// <summary>
    /// A hash of a random password nobody knows, made once per process with Identity's default hasher – the one the app
    /// uses, so checking against it costs the same as checking a real user's password.
    /// </summary>
    private static readonly Lazy<string> DummyPasswordHash = new(() =>
        new PasswordHasher<AppUser>().HashPassword(new AppUser(), Guid.NewGuid().ToString("N")));

    private void VerifyAgainstDummyHash(string password) =>
        userManager.PasswordHasher.VerifyHashedPassword(new AppUser(), DummyPasswordHash.Value, password);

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
                    AuditAction.TwoFactorDeviceRemembered, TwoFactorKeys.AuditEntityType, AuditEntityId(user), [],
                    user.Id, actorKind, currentUser.Channel, UtcNow));
                await db.SaveChangesAsync(cancellationToken);
            }
        }

        if (result.Succeeded)
            return Result.Success();

        return result.IsLockedOut || await userManager.IsLockedOutAsync(user)
            ? Result.Failure(AccountErrors.LockedOut)
            : Result.Failure(AccountErrors.InvalidTwoFactorCode);
    }

    public async Task<Result<TwoFactorSetupResponse>> GetTwoFactorSetupAsync(string userId, CancellationToken cancellationToken = default)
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

    public async Task<Result<IReadOnlyList<string>>> EnableTwoFactorAsync(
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
        AddAccountEvent(AuditAction.TwoFactorEnabled, user);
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

        AddAccountEvent(AuditAction.RecoveryCodesRenewed, user);
        return Result.Success(await NewRecoveryCodesAsync(user));
    }

    public async Task<Result> ResetAuthenticatorAsync(string userId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var user = await userManager.FindByIdAsync(userId);
        if (user is null)
            return Result.Failure(AccountErrors.UserNotFound);

        AddAccountEvent(AuditAction.TwoFactorReset, user);
        await userManager.SetTwoFactorEnabledAsync(user, false);
        await userManager.ResetAuthenticatorKeyAsync(user);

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
        AddAccountEvent(AuditAction.TwoFactorDevicesForgotten, user);
        await userManager.UpdateSecurityStampAsync(user);

        // This browser: drop its remember cookie, and renew the session's cookie so it survives the new stamp.
        await signInManager.ForgetTwoFactorClientAsync();
        await signInManager.RefreshSignInAsync(user);
        return Result.Success();
    }

    /// <summary>Recovery codes: 10, single use; Identity keeps them in <c>AspNetUserTokens</c>.</summary>
    private async Task<IReadOnlyList<string>> NewRecoveryCodesAsync(AppUser user) =>
        [.. await userManager.GenerateNewTwoFactorRecoveryCodesAsync(user, TwoFactorKeys.RecoveryCodeCount) ?? []];

    /// <summary>
    /// A security event about the user's own account (the admin has no <c>Customer</c> row, so the entity is the Identity
    /// user). Added to the context: the next UserManager save writes it together with the change.
    /// </summary>
    private void AddAccountEvent(AuditAction action, AppUser user) =>
        db.Add(AuditEntry.Create(action, TwoFactorKeys.AuditEntityType, AuditEntityId(user), [], currentUser, UtcNow));

    private static Guid AuditEntityId(AppUser user) => Guid.TryParse(user.Id, out var id) ? id : Guid.Empty;

    public Task LogoutAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return signInManager.SignOutAsync();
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
        return Result.Success();
    }

    public async Task<Result> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // Check the display name before anything is written.
        var nameCheck = DomainResult.Try(() => Domain.ValueObjects.DisplayName.Create(request.DisplayName));
        if (nameCheck.IsFailure)
            return nameCheck;

        var email = request.Email.Trim();
        if (await userManager.FindByEmailAsync(email) is not null)
            return Result.Failure(AccountErrors.EmailTaken);

        // UserManager saves on every call, so an explicit transaction makes user + role + customer one commit.
        // With retry-on-failure enabled, a user transaction must run inside the execution strategy.
        var strategy = db.Database.CreateExecutionStrategy();
        var (result, user) = await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

            var newUser = new AppUser
            {
                UserName = email,
                Email = email,
                RegisteredAtUtc = timeProvider.GetUtcNow().UtcDateTime,
            };
            var created = await userManager.CreateAsync(newUser, request.Password);
            if (!created.Succeeded)
            {
                // RequireUniqueEmail also catches the race of two registrations with the same address.
                return (created.Errors.Any(e => e.Code is DuplicateEmailCode or DuplicateUserNameCode)
                    ? Result.Failure(AccountErrors.EmailTaken)
                    : Result.Failure(AccountErrors.RegistrationRejected(created.Errors.Select(e => e.Description))), (AppUser?)null);
            }

            // Always the Customer role. Nothing a visitor sends can choose another role.
            var role = await userManager.AddToRoleAsync(newUser, Roles.Customer);
            if (!role.Succeeded)
                throw new InvalidOperationException(
                    $"Adding a new user to the {Roles.Customer} role failed: {string.Join(" ", role.Errors.Select(e => e.Description))}");

            var customer = Customer.Create(newUser.Id, request.DisplayName);
            db.Customers.Add(customer);
            // The confirmation e-mail, in the same transaction (outbox): no account without its e-mail, and no e-mail
            // for an account that was not saved.
            AddAccountEmail(customer.Id, newUser.Id, AccountEmailKind.ConfirmEmail);
            await db.SaveChangesAsync(cancellationToken);

            await transaction.CommitAsync(cancellationToken);
            return (Result.Success(), newUser);
        });

        if (result.IsFailure)
        {
            // Nothing was committed; forget what the failed attempt left in the change tracker.
            db.ChangeTracker.Clear();
            return result;
        }

        await signInManager.SignInAsync(user!, isPersistent: false);
        return Result.Success();
    }

    public async Task<Result<ProfileResponse>> GetProfileAsync(string userId, CancellationToken cancellationToken = default)
    {
        // One query over Identity and the shop's table: same database, same context.
        var profile = await db.Customers
            .Where(c => c.UserId == userId)
            .Join(db.Users, c => c.UserId, u => u.Id, (c, u) => new ProfileResponse(u.Email!, c.DisplayName.Value))
            .SingleOrDefaultAsync(cancellationToken);

        return profile is null ? Result.Failure<ProfileResponse>(AccountErrors.NotACustomer) : Result.Success(profile);
    }

    public async Task RefreshSignInAsync(string userId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (await userManager.FindByIdAsync(userId) is { } user)
            await signInManager.RefreshSignInAsync(user);
    }

    public async Task<Result> DeleteCustomerAsync(string userId, DeleteAccountRequest request, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var user = await userManager.FindByIdAsync(userId);
        if (user is null)
            return Result.Failure(AccountErrors.UserNotFound);

        if (await userManager.IsInRoleAsync(user, Roles.Admin) || !await db.Customers.AnyAsync(c => c.UserId == userId, cancellationToken))
            return Result.Failure(AccountErrors.NotACustomer);

        var check = await signInManager.CheckPasswordSignInAsync(user, request.Password, lockoutOnFailure: true);
        if (check.IsLockedOut)
            return Result.Failure(AccountErrors.LockedOut);
        if (!check.Succeeded)
            return Result.Failure(AccountErrors.IncorrectPassword);

        // One transaction: check for open orders, anonymise the finished ones, then delete the user. The database
        // cascades the delete to the customer, their basket and their reviews, and sets Orders.CustomerId to NULL.
        // The check is INSIDE the transaction, and the transaction is Serializable: reading the customer's orders takes a
        // key-range lock (index IX_Orders_CustomerId), so a checkout cannot add an order between the check and the delete
        // – it waits, and then fails because the customer is gone. Checked outside, an order placed a moment too late
        // would have hit Anonymise() on an open order and ended as an exception page.
        var strategy = db.Database.CreateExecutionStrategy();
        var result = await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);

            var orders = await db.Orders.Where(o => o.Customer != null && o.Customer.UserId == userId).ToListAsync(cancellationToken);
            // An order on its way still needs the customer's address.
            if (orders.Any(o => o.IsOpen))
                return Result.Failure(OrderErrors.HasOpenOrders);

            foreach (var order in orders)
                order.Anonymise();

            // The database cascades the delete to the customer, the basket and the reviews – the audit interceptor never
            // sees those rows, so the deletion is recorded as one event. Its actor (the customer) becomes NULL with the
            // rest of their entries when the user row goes (SET NULL).
            var customerId = await db.Customers.Where(c => c.UserId == userId).Select(c => c.Id).SingleAsync(cancellationToken);
            db.Add(AuditEntry.Create(AuditAction.AccountDeleted, nameof(Customer), customerId, [], currentUser, UtcNow));
            await db.SaveChangesAsync(cancellationToken);

            var deleted = await userManager.DeleteAsync(user);
            if (!deleted.Succeeded)
                throw new InvalidOperationException(string.Join(" ", deleted.Errors.Select(e => e.Description)));

            await transaction.CommitAsync(cancellationToken);
            return Result.Success();
        });

        if (result.IsFailure)
        {
            // Nothing was committed; the loaded orders must not be saved by a later SaveChanges of this request.
            db.ChangeTracker.Clear();
            return result;
        }

        await signInManager.SignOutAsync();
        return Result.Success();
    }

    public async Task ResendConfirmationAsync(string userId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var user = await userManager.FindByIdAsync(userId);
        if (user is null || user.EmailConfirmed)
            return;

        await QueueAccountEmailAsync(user, AccountEmailKind.ConfirmEmail, cancellationToken);
    }

    public async Task<Result> ConfirmEmailAsync(ConfirmEmailRequest request, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var user = await userManager.FindByIdAsync(request.UserId);
        if (user is null)
            return Result.Failure(AccountErrors.InvalidToken);
        // A second click on the same link is not an error.
        if (user.EmailConfirmed)
            return Result.Success();

        var confirmed = await userManager.ConfirmEmailAsync(user, request.Token);
        return confirmed.Succeeded ? Result.Success() : Result.Failure(AccountErrors.InvalidToken);
    }

    public async Task RequestPasswordResetAsync(ForgotPasswordRequest request, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // Every "no" below ends silently: the page says the same for every address (no user enumeration). The work is
        // small either way – at most one INSERT – so the response time does not tell much either.
        var user = await userManager.FindByEmailAsync(request.Email.Trim());
        if (user is null || AccountRules.IsBlocked(user, timeProvider))
            return;

        await QueueAccountEmailAsync(user, AccountEmailKind.ResetPassword, cancellationToken);
    }

    public async Task<Result> ResetPasswordAsync(ResetPasswordRequest request, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var user = await userManager.FindByIdAsync(request.UserId);
        if (user is null)
            return Result.Failure(AccountErrors.InvalidToken);

        // A security event, written by the same SaveChanges as the new password (UserManager saves the whole context).
        // The visitor is not signed in, but the token proves who they are: the actor is that customer.
        var customerId = await db.Customers.Where(c => c.UserId == user.Id).Select(c => (Guid?)c.Id).SingleOrDefaultAsync(cancellationToken);
        var resetEvent = customerId is { } id
            ? db.Add(AuditEntry.Create(
                AuditAction.PasswordReset, nameof(Customer), id, [], user.Id, AuditActorKind.Customer, currentUser.Channel, UtcNow))
            : null;

        // Checks the token first (bound to the security stamp: used once, dead after a block or another reset), then the
        // password policy; on success it writes a new security stamp, so every other session ends. The lockout stays
        // as it is: a reset is never a way around "blocked".
        var reset = await userManager.ResetPasswordAsync(user, request.Token, request.NewPassword);
        if (!reset.Succeeded)
        {
            // Nothing was saved: the event must not be written by a later save of this request.
            if (resetEvent is not null)
                resetEvent.State = EntityState.Detached;

            return reset.Errors.Any(e => e.Code == InvalidTokenCode)
                ? Result.Failure(AccountErrors.InvalidToken)
                : Result.Failure(AccountErrors.PasswordRejected(reset.Errors.Select(e => e.Description)));
        }

        // The link came through the mailbox, so the address is proven as well.
        if (!user.EmailConfirmed)
        {
            user.EmailConfirmed = true;
            var updated = await userManager.UpdateAsync(user);
            if (!updated.Succeeded)
                throw new InvalidOperationException(string.Join(" ", updated.Errors.Select(e => e.Description)));
        }

        return Result.Success();
    }

    /// <summary>
    /// Queues an account e-mail for a customer – unless one of the same kind is still waiting or was sent less than
    /// <see cref="AccountEmailMessage.MinInterval"/> ago. Not a customer (the admin): nothing.
    /// </summary>
    private async Task QueueAccountEmailAsync(AppUser user, AccountEmailKind kind, CancellationToken cancellationToken)
    {
        var customerId = await db.Customers
            .Where(c => c.UserId == user.Id)
            .Select(c => (Guid?)c.Id)
            .SingleOrDefaultAsync(cancellationToken);
        if (customerId is not { } id)
            return;

        var type = AccountEmailMessage.TypeFor(kind);
        var recentSince = UtcNow - AccountEmailMessage.MinInterval;
        var recent = await db.Set<OutboxMessage>().AnyAsync(
            m => m.CustomerId == id && m.Type == type
                && ((m.SentAtUtc == null && m.FailedAtUtc == null) || m.SentAtUtc > recentSince),
            cancellationToken);
        if (recent)
            return;

        AddAccountEmail(id, user.Id, kind);
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>The outbox message holds only the kind and the user id – the token is made when it is sent.</summary>
    private void AddAccountEmail(Guid customerId, string userId, AccountEmailKind kind) =>
        db.Set<OutboxMessage>().Add(OutboxMessage.Create(
            AccountEmailMessage.TypeFor(kind), new AccountEmailMessage(kind, userId).Serialize(), customerId, UtcNow));

    private DateTime UtcNow => timeProvider.GetUtcNow().UtcDateTime;
}
