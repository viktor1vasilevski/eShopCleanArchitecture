namespace eShopMonolith.Application.Requests.Account;

/// <summary>Creates a customer account. Registration can never create an admin.</summary>
public sealed record RegisterRequest(string DisplayName, string Email, string Password, string ConfirmPassword);

public sealed record ChangeDisplayNameRequest(string DisplayName);

/// <param name="Password">The current password, to confirm that the owner really wants this.</param>
public sealed record DeleteAccountRequest(string Password);
