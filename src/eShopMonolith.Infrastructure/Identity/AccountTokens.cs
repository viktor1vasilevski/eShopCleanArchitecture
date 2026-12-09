using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace eShopMonolith.Infrastructure.Identity;

/// <summary>The two links have different risks, so different lifespans (Identity's default: one day for all).</summary>
internal static class AccountTokens
{
    /// <summary>A reset link is a key to the account: short.</summary>
    public static readonly TimeSpan PasswordResetLifespan = TimeSpan.FromHours(1);

    /// <summary>A confirmation link only proves the mailbox: it may wait over a weekend.</summary>
    public static readonly TimeSpan EmailConfirmationLifespan = TimeSpan.FromDays(3);

    /// <summary>In <see cref="TokenOptions"/>.</summary>
    public const string PasswordResetProviderName = "PasswordReset";
}

/// <summary>Options of <see cref="PasswordResetTokenProvider"/>: its own type, so its lifespan is its own.</summary>
internal sealed class PasswordResetTokenProviderOptions : DataProtectionTokenProviderOptions;

/// <summary>
/// The token is bound to the security stamp: a reset changes it, so a link works once, and blocking the customer
/// makes a waiting link useless.
/// </summary>
internal sealed class PasswordResetTokenProvider(
    IDataProtectionProvider dataProtectionProvider,
    IOptions<PasswordResetTokenProviderOptions> options,
    ILogger<DataProtectorTokenProvider<AppUser>> logger)
    : DataProtectorTokenProvider<AppUser>(dataProtectionProvider, options, logger);
