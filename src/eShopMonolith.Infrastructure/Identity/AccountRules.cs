namespace eShopMonolith.Infrastructure.Identity;

internal static class AccountRules
{
    /// <summary>
    /// Blocked by the admin (lockout until the end of time), not the short lockout after wrong passwords: somebody who
    /// guessed wrong must still be able to reset the password.
    /// </summary>
    public static bool IsBlocked(AppUser user, TimeProvider timeProvider) =>
        user.LockoutEnd is { } end && end > timeProvider.GetUtcNow().AddYears(1);
}
