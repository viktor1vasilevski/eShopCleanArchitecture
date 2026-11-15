namespace eShopMonolith.Application.Responses.Account;

/// <summary>
/// What the account rules need to know about an Identity user (<see cref="Interfaces.IIdentityAccounts"/>) – no Identity
/// type crosses into Application.
/// </summary>
/// <param name="IsBlocked">Blocked by the admin – not the short lockout after wrong passwords.</param>
public sealed record AccountUser(string Id, string Email, bool EmailConfirmed, bool IsBlocked);

/// <summary>The outcome of checking a user's password (a wrong one counts towards the lockout).</summary>
public enum PasswordCheck
{
    Succeeded = 1,
    Wrong = 2,
    LockedOut = 3,
}
