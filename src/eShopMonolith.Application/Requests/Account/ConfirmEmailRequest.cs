namespace eShopMonolith.Application.Requests.Account;

/// <summary>The user id and token from the link in the confirmation e-mail.</summary>
public sealed record ConfirmEmailRequest(string UserId, string Token);
