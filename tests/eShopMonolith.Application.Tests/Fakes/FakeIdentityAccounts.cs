using eShopMonolith.Application.Constants;
using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Responses.Account;
using eShopMonolith.Application.Responses.Shared;

namespace eShopMonolith.Application.Tests.Fakes;

/// <summary>
/// Identity in memory: users with a password, a confirmation token and a reset token. Records what was done to them, so
/// a test can check what the rules asked Identity for.
/// </summary>
internal sealed class FakeIdentityAccounts : IIdentityAccounts
{
    public sealed class User(string id, string email, string password)
    {
        public string Id { get; } = id;
        public string Email { get; } = email;
        public string Password { get; set; } = password;
        public bool EmailConfirmed { get; set; }
        public bool IsBlocked { get; set; }
        public bool IsAdmin { get; set; }
        public bool LockedOut { get; set; }
        public string ConfirmationToken { get; } = "confirm-" + id;
        public string ResetToken { get; } = "reset-" + id;
    }

    public List<User> Users { get; } = [];
    public List<string> Deleted { get; } = [];
    public string? SignedIn { get; private set; }
    public bool SignedOut { get; private set; }

    /// <summary>When set, creating a user fails with this error (e.g. a password the policy refuses).</summary>
    public Error? CreateFails { get; set; }

    public User Add(string email, string password = "Secret123!", bool confirmed = true)
    {
        var user = new User(Guid.NewGuid().ToString(), email, password) { EmailConfirmed = confirmed };
        Users.Add(user);
        return user;
    }

    public Task<AccountUser?> FindByIdAsync(string userId, CancellationToken cancellationToken = default) =>
        Task.FromResult(ToAccountUser(Users.SingleOrDefault(u => u.Id == userId)));

    public Task<AccountUser?> FindByEmailAsync(string email, CancellationToken cancellationToken = default) =>
        Task.FromResult(ToAccountUser(Users.SingleOrDefault(u => string.Equals(u.Email, email, StringComparison.OrdinalIgnoreCase))));

    public Task<bool> IsAdminAsync(string userId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Get(userId).IsAdmin);

    public Task<Result<string>> CreateCustomerUserAsync(string email, string password, CancellationToken cancellationToken = default)
    {
        if (CreateFails is { } error)
            return Task.FromResult(Result.Failure<string>(error));
        if (Users.Any(u => string.Equals(u.Email, email, StringComparison.OrdinalIgnoreCase)))
            return Task.FromResult(Result.Failure<string>(AccountErrors.EmailTaken));

        return Task.FromResult(Result.Success(Add(email, password, confirmed: false).Id));
    }

    public Task<PasswordCheck> CheckPasswordAsync(string userId, string password, CancellationToken cancellationToken = default)
    {
        var user = Get(userId);
        return Task.FromResult(user.LockedOut ? PasswordCheck.LockedOut
            : user.Password == password ? PasswordCheck.Succeeded
            : PasswordCheck.Wrong);
    }

    public Task DeleteUserAsync(string userId, CancellationToken cancellationToken = default)
    {
        Users.Remove(Get(userId));
        Deleted.Add(userId);
        return Task.CompletedTask;
    }

    public Task<bool> ConfirmEmailAsync(string userId, string token, CancellationToken cancellationToken = default)
    {
        var user = Get(userId);
        if (token != user.ConfirmationToken)
            return Task.FromResult(false);

        user.EmailConfirmed = true;
        return Task.FromResult(true);
    }

    public Task MarkEmailConfirmedAsync(string userId, CancellationToken cancellationToken = default)
    {
        Get(userId).EmailConfirmed = true;
        return Task.CompletedTask;
    }

    public Task<Result> ResetPasswordAsync(string userId, string token, string newPassword, CancellationToken cancellationToken = default)
    {
        var user = Get(userId);
        if (token != user.ResetToken)
            return Task.FromResult(Result.Failure(AccountErrors.InvalidToken));

        user.Password = newPassword;
        return Task.FromResult(Result.Success());
    }

    public Task SignInAsync(string userId, CancellationToken cancellationToken = default)
    {
        SignedIn = userId;
        return Task.CompletedTask;
    }

    public Task SignOutAsync(CancellationToken cancellationToken = default)
    {
        SignedOut = true;
        return Task.CompletedTask;
    }

    private User Get(string userId) => Users.Single(u => u.Id == userId);

    private static AccountUser? ToAccountUser(User? user) =>
        user is null ? null : new AccountUser(user.Id, user.Email, user.EmailConfirmed, user.IsBlocked);
}
