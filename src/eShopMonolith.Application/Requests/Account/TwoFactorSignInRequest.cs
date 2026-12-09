namespace eShopMonolith.Application.Requests.Account;

/// <param name="RememberDevice">This browser skips the code step for 30 days. Ignored for a recovery code.</param>
public sealed record TwoFactorSignInRequest(string Code, bool RememberMe, bool IsRecoveryCode, bool RememberDevice = false);
