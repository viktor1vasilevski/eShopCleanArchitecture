namespace eShopMonolith.Application.Requests.Account;

/// <summary>"Send me a link to reset my password."</summary>
public sealed record ForgotPasswordRequest(string Email);
