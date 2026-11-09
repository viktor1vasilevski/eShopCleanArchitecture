namespace eShopMonolith.Application.Requests.Account;

public sealed record LoginRequest(string Email, string Password, bool RememberMe);
