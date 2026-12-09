using System.Text;

namespace eShopMonolith.Infrastructure.Identity;

/// <summary>Helpers around the authenticator key (TOTP, RFC 6238).</summary>
internal static class TwoFactorKeys
{
    /// <summary>The name an authenticator app shows above the codes.</summary>
    public const string Issuer = "eShopMonolith";

    public const int RecoveryCodeCount = 10;

    /// <summary>2FA events are about the Identity user: an admin has no Customer.</summary>
    public const string AuditEntityType = "User";

    public static Guid AuditEntityId(AppUser user) => Guid.TryParse(user.Id, out var id) ? id : Guid.Empty;

    /// <summary>"abcd efgh ijkl …" – lower case in groups of four, easier to type than one long block.</summary>
    public static string FormatForTyping(string key)
    {
        var text = new StringBuilder();
        for (var i = 0; i < key.Length; i += 4)
        {
            if (i > 0)
                text.Append(' ');
            text.Append(key.AsSpan(i, Math.Min(4, key.Length - i)));
        }

        return text.ToString().ToLowerInvariant();
    }

    /// <summary>The <c>otpauth://</c> link in the QR code.</summary>
    public static string AuthenticatorUri(string email, string key) =>
        $"otpauth://totp/{Uri.EscapeDataString(Issuer)}:{Uri.EscapeDataString(email)}?secret={key}&issuer={Uri.EscapeDataString(Issuer)}&digits=6";
}
