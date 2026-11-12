using System.Data;
using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Helpers;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Requests.Account;
using eShopMonolith.Application.Responses.Account;
using eShopMonolith.Application.Responses.Shared;
using eShopMonolith.Domain.Constants;
using eShopMonolith.Domain.Entities;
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
    TimeProvider timeProvider) : IAccountService
{
    // Identity's error codes we react to.
    private const string PasswordMismatchCode = nameof(IdentityErrorDescriber.PasswordMismatch);
    private const string DuplicateEmailCode = nameof(IdentityErrorDescriber.DuplicateEmail);
    private const string DuplicateUserNameCode = nameof(IdentityErrorDescriber.DuplicateUserName);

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

            db.Customers.Add(Customer.Create(newUser.Id, request.DisplayName));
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
}
