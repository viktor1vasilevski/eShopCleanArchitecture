namespace eShopMonolith.Application.Requests.Account;

/// <param name="Password">The current password, to confirm that the owner really wants this.</param>
public sealed record DeleteAccountRequest(string Password);
