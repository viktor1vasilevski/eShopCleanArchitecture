namespace eShopMonolith.Application.Requests.Account;

/// <summary>The second step of a sign-in: the code from the authenticator app, or one of the recovery codes.</summary>
public sealed record TwoFactorSignInRequest(string Code, bool RememberMe, bool IsRecoveryCode);
