namespace eShopMonolith.Application.Requests.Account;

/// <summary>The second step of a sign-in: the code from the authenticator app, or one of the recovery codes.</summary>
/// <param name="RememberDevice">
/// "Don't ask for a code on this device" (Phase 17): this browser skips the code step for 30 days. Ignored for a
/// recovery code.
/// </param>
public sealed record TwoFactorSignInRequest(string Code, bool RememberMe, bool IsRecoveryCode, bool RememberDevice = false);
