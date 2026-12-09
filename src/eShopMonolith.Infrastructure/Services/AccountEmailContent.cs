using eShopMonolith.Application.Interfaces;
using eShopMonolith.Application.Messaging;
using eShopMonolith.Application.Responses.Account;
using eShopMonolith.Infrastructure.Context;
using eShopMonolith.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace eShopMonolith.Infrastructure.Services;

/// <summary>The address now (it may have changed) and a <b>fresh</b> token, so no token is ever stored.</summary>
internal sealed class AccountEmailContent(
    UserManager<AppUser> userManager,
    AppDbContext db,
    TimeProvider timeProvider) : IAccountEmailContent
{
    public async Task<AccountEmailDetails?> GetAsync(AccountEmailKind kind, string userId, CancellationToken cancellationToken = default)
    {
        var user = await userManager.FindByIdAsync(userId);
        if (user?.Email is null || AccountRules.IsBlocked(user, timeProvider))
            return null;

        // Only customers: the admin has no Customer row.
        var displayName = await db.Customers
            .Where(c => c.UserId == userId)
            .Select(c => c.DisplayName.Value)
            .SingleOrDefaultAsync(cancellationToken);
        if (displayName is null)
            return null;

        switch (kind)
        {
            case AccountEmailKind.ConfirmEmail:
                if (user.EmailConfirmed)
                    return null; // confirmed meanwhile (e.g. through a password reset): nothing to do
                return new AccountEmailDetails(
                    user.Email, displayName, await userManager.GenerateEmailConfirmationTokenAsync(user), AccountTokens.EmailConfirmationLifespan);

            case AccountEmailKind.ResetPassword:
                return new AccountEmailDetails(
                    user.Email, displayName, await userManager.GeneratePasswordResetTokenAsync(user), AccountTokens.PasswordResetLifespan);

            default:
                throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown account e-mail kind.");
        }
    }
}
