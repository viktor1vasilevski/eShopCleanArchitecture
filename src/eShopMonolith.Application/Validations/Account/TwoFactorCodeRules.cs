namespace eShopMonolith.Application.Validations.Account;

/// <summary>The shapes of the codes a person types: from the authenticator app, or a recovery code.</summary>
public static class TwoFactorCodeRules
{
    public const int AuthenticatorCodeLength = 6;
    public const int RecoveryCodeMaxLength = 32;

    /// <summary>Apps show "123 456"; people type "123-456" too. Both are the code 123456.</summary>
    public static string Normalize(string? code) =>
        new((code ?? string.Empty).Where(c => !char.IsWhiteSpace(c) && c != '-').ToArray());

    /// <summary>
    /// Recovery codes keep their dash: Identity stores them as "ABCDE-FGHIJ" and compares exactly. Only spaces (from
    /// copying) are removed.
    /// </summary>
    public static string NormalizeRecoveryCode(string? code) =>
        new((code ?? string.Empty).Where(c => !char.IsWhiteSpace(c)).ToArray());

    public static bool IsAuthenticatorCode(string? code) =>
        Normalize(code) is { Length: AuthenticatorCodeLength } digits && digits.All(char.IsAsciiDigit);
}
