namespace eShopMonolith.Infrastructure.Identity;

/// <summary>Small rules about Identity users that more than one service needs.</summary>
internal static class AccountRules
{
    /// <summary>
    /// Blocked by the admin (<c>CustomerDirectory.SetBlockedAsync</c>: lockout until the end of time) – not the
    /// 15-minute lockout after wrong passwords: somebody who forgot the password and then guessed wrong must still be
    /// able to reset it.
    /// </summary>
    public static bool IsBlocked(AppUser user, TimeProvider timeProvider) =>
        user.LockoutEnd is { } end && end > timeProvider.GetUtcNow().AddYears(1);
}
