namespace eShopMonolith.Application.Responses.Account;

/// <summary>A customer's own account: the e-mail (Identity) and the display name (<c>Customer</c>).</summary>
public sealed record ProfileResponse(string Email, string DisplayName);
