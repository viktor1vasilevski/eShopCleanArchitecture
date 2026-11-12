namespace eShopMonolith.Application.Requests.Account;

/// <summary>Creates a customer account. Registration can never create an admin.</summary>
public sealed record RegisterRequest(string DisplayName, string Email, string Password, string ConfirmPassword);
