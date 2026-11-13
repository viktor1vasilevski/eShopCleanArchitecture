namespace eShopMonolith.Application.Responses.Account;

/// <summary>What the two-factor page of the admin shows.</summary>
/// <param name="SharedKey">The secret for the authenticator app, in groups of four for typing; personal and secret.</param>
/// <param name="AuthenticatorUri">The <c>otpauth://</c> link the QR code holds (contains the same secret).</param>
public sealed record TwoFactorSetupResponse(bool IsEnabled, string SharedKey, string AuthenticatorUri, int RecoveryCodesLeft)
{
    public override string ToString() => $"TwoFactorSetup (enabled: {IsEnabled})";
}
