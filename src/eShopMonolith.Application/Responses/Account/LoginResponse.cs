namespace eShopMonolith.Application.Responses.Account;

/// <param name="RequiresTwoFactor">
/// The password was right, but the account has two-factor sign-in: the user is <b>not</b> signed in yet and must enter
/// the code from the authenticator app next.
/// </param>
public sealed record LoginResponse(string Email, bool IsAdmin, bool RequiresTwoFactor = false);
