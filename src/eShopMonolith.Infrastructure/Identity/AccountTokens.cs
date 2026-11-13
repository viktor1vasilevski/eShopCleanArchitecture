using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace eShopMonolith.Infrastructure.Identity;

/// <summary>
/// How long the links in account e-mails work. Identity's default is one day for every token; these two have
/// different risks, so they get different lifespans.
/// </summary>
internal static class AccountTokens
{
    /// <summary>A reset link is a key to the account: short.</summary>
    public static readonly TimeSpan PasswordResetLifespan = TimeSpan.FromHours(1);

    /// <summary>A confirmation link only proves the mailbox: it may wait over a weekend.</summary>
    public static readonly TimeSpan EmailConfirmationLifespan = TimeSpan.FromDays(3);

    /// <summary>The name of <see cref="PasswordResetTokenProvider"/> in <see cref="TokenOptions"/>.</summary>
    public const string PasswordResetProviderName = "PasswordReset";
}

/// <summary>Options of <see cref="PasswordResetTokenProvider"/>: its own type, so its lifespan is its own.</summary>
internal sealed class PasswordResetTokenProviderOptions : DataProtectionTokenProviderOptions;

/// <summary>
/// Identity's data-protection token provider with the reset lifespan. Like the default provider, a token is bound to
/// the user's security stamp: a reset changes the stamp, so the same link works only once – and blocking the customer
/// (new stamp) makes a waiting link useless.
/// </summary>
internal sealed class PasswordResetTokenProvider(
    IDataProtectionProvider dataProtectionProvider,
    IOptions<PasswordResetTokenProviderOptions> options,
    ILogger<DataProtectorTokenProvider<AppUser>> logger)
    : DataProtectorTokenProvider<AppUser>(dataProtectionProvider, options, logger);
