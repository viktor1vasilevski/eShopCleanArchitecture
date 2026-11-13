namespace eShopMonolith.Application.Requests.Account;

/// <summary>Turns two-factor sign-in on: the first code from the newly set-up authenticator app proves it works.</summary>
public sealed record EnableTwoFactorRequest(string Code);
